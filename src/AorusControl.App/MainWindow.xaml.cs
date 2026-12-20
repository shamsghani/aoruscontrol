using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using AorusControl.Core.Hardware;
using AorusControl.Core.Models;
using AorusControl.Core.Services;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;

namespace AorusControl.App;

public partial class MainWindow : Window
{
    private const int MaxTrendSamples = 120;
    private const int WmPowerBroadcast = 0x0218;
    private const int WmHotkey = 0x0312;
    private const int HotkeyIdMarkEvent = 0xA001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModNoRepeat = 0x4000;
    private const uint VkM = 0x4D;
    private const int PbtApmSuspend = 0x0004;
    private const int PbtApmResumeSuspend = 0x0007;
    private const int PbtApmPowerStatusChange = 0x000A;
    private const int PbtApmResumeAutomatic = 0x0012;
    private const int PbtPowerSettingChange = 0x8013;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, int flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [StructLayout(LayoutKind.Sequential)]
    private struct FlashWInfo
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    private const uint FlashWStop = 0;
    private const uint FlashWAll = 3;
    private const uint FlashWTimerNoFg = 12;

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FlashWInfo pwfi);

    private readonly GigabyteWmiReader _wmiReader = new();
    private readonly GigabyteWmiWriter _wmiWriter = new();
    private readonly NvmlReader _nvmlReader = new();
    private readonly WindowsPowerReader _powerReader = new();
    private readonly PassiveCoreClockReader _clockReader = new();
    private readonly HwinfoSharedMemoryReader _hwinfoReader = new();
    private readonly CompanionProcessDetector _companionDetector = new();
    private readonly WindowsPowerController _powerCtrl = new();
    private readonly ThermalGuard _thermalGuard = new();
    private readonly AppCoordinator _coordinator;
    private readonly CsvTelemetryLogger _csvLogger = new();
    private readonly GovernorDecisionLogger _govLogger = new();
    private readonly TrayManager _trayManager = new();
    private readonly DispatcherTimer _pollTimer = new();
    private readonly List<TelemetrySnapshot> _history = new(MaxTrendSamples);
    private readonly SemaphoreSlim _clockProbeLock = new(1, 1);
    private readonly PowerEventDebouncer _powerDebouncer = new();
    private readonly object _powerLogLock = new();

    private bool _guardCutoffMuted;
    private bool _govAlertMuted;
    private bool _cutoffFlashHigh;
    private bool _taskbarFlashing;
    private GuardState _lastGuardState = GuardState.Ok;
    private bool _explicitExit;
    private bool _shownMinimizeHint;
    private bool _curveLoaded;
    private bool _chargeSliderSynced;
    private bool _managingPowerPlan;
    private bool _uiInitializing = true;
    private Guid _originalPowerPlanGuid;
    private Guid _managedPowerPlanGuid;
    private Guid _lastExternalWarnedGuid;
    private string? _externalPlanWarningText;
    private DateTime _lastPollUtc = DateTime.UtcNow;
    private IntPtr _powerNotifyHandle;
    private bool _hotkeyRegistered;
    private HwndSource? _hwndSource;
    private PowerEventListener? _powerEventListener;
    private System.Threading.Timer? _watchdogHeartbeatTimer;
    private volatile bool _simulateHangStopHeartbeat;
    private const double MaxPollStallBeforeStopHeartbeatSec = 15.0;
    private long _lastPollCompletedUtcTicks = DateTime.UtcNow.Ticks;
    private int _heartbeatStallLogged;
    private StreamWriter? _powerEventLogWriter;
    private string? _powerEventLogPath;
    private DateTime _lastAlarmBeepUtc = DateTime.MinValue;
    private string? _pendingEventMark;
    private int _eventMarkCount;
    private long? _pendingCrashKp41RecordId;
    private bool _pollInProgress;
    private bool _armToggleGuard;
    private bool _planAutoEnabledByGovernor;
    private bool _preArmAutoReclaimState;
    private bool _pendingResumeResync;
    private string? _govAlertWarningText;
    private string? _tugOfWarWarningText;
    private DateTime _tugOfWarExpiresUtc;
    private string? _pausedAutoPowerPlanPath;
    private readonly Queue<DateTime> _recentReclaimUtc = new();
    private bool _tugOfWarNotified;
    private SimulatedSensorOverride _simOverride = new();
    private int _simTickCount;
    private readonly bool _testHarnessEnabled;
    private readonly string? _testControlPath;
    private readonly string? _testStatusPath;
    private readonly string? _testPausedPath;
    private string? _armedTestPausePoint;
    private int _testControlLineCursor;
    private DispatcherTimer? _testControlTimer;

    public MainWindow(bool testHarnessEnabled = false, string? testControlPath = null)
    {
        _testHarnessEnabled = testHarnessEnabled && !string.IsNullOrWhiteSpace(testControlPath);
        if (_testHarnessEnabled)
        {
            _testControlPath = System.IO.Path.GetFullPath(testControlPath!);
            _testStatusPath = _testControlPath + ".status.txt";
            _testPausedPath = _testControlPath + ".paused.txt";
        }

        InitializeComponent();
        string logsDir = GetLogsDirectory();
        int pid = Environment.ProcessId;
        string runId = Guid.NewGuid().ToString("N");
        string wdStatePath = System.IO.Path.Combine(logsDir, $"watchdog-state-app-{pid}-{runId}.json");
        string wdHbPath = System.IO.Path.Combine(logsDir, $"watchdog-hb-app-{pid}-{runId}.txt");
        string wdExe = ResolveWatchdogExePath() ?? System.IO.Path.Combine(AppContext.BaseDirectory, "aorus-watchdog.exe");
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
            msg =>
            {
                _govLogger.WriteExecutionNote(msg);
                LogPowerEvent(msg);
            },
            testBeforeWriteHook);

        _coordinator = new AppCoordinator(
            AppSettingsStore.LoadV2(),
            reconciler,
            watchdog,
            wdStatePath);
        _watchdogHeartbeatTimer = new System.Threading.Timer(_ => TouchPowerWatchdogHeartbeat(), null, 500, 500);

        if (System.Windows.Application.Current != null)
        {
            System.Windows.Application.Current.SessionEnding += (_, _) =>
            {
                _explicitExit = true;
                Close();
            };
        }

        bool isAdmin = Program.IsAdministrator();
        UpdateAdminBadge(isAdmin);
        UpdateGovernorModeVisuals(armed: false);

        _trayManager.OpenRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _trayManager.ToggleLoggingRequested += () => Dispatcher.Invoke(ToggleCsvLogging);
        _trayManager.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        _pollTimer.Interval = TimeSpan.FromMilliseconds(1000);
        _pollTimer.Tick += (_, _) => PollOnce();
        _pollTimer.Start();

        Loaded += (_, _) =>
        {
            InitializeCpuCapSettingsUi();
            ApplyGuardInputs(writeBackToUi: true);
            CheckStaleWatchdogStateOnStartup();
            CheckStaleGpuLockOnStartup();
            CheckUncleanShutdownOnStartup();
            RegisterPowerNotifications();
            PollOnce();
            RefreshFanCurve();
            if (_testHarnessEnabled && _testControlPath != null)
            {
                _testControlTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _testControlTimer.Tick += (_, _) => ProcessTestControlCommands();
                _testControlTimer.Start();
            }
        };
    }

    private void CheckUncleanShutdownOnStartup()
    {
        UncleanShutdownReport rep = CrashRecoveryInspector.CheckForUncleanShutdown(GetLogsDirectory(), tailRows: 5);
        if (!rep.Detected) return;

        _pendingCrashKp41RecordId = rep.Kp41RecordId;
        CrashRecoveryHeadlineText.Text = rep.Headline;
        CrashRecoveryDetailsText.Text = rep.LastRowSummaries.Count > 0
            ? $"Last readings ({System.IO.Path.GetFileName(rep.SessionCsvPath)}):\n" + string.Join("\n", rep.LastRowSummaries)
            : "No prior Stage 4 telemetry CSV rows were found for that session.";
        CrashRecoveryBanner.Visibility = Visibility.Visible;
        _trayManager.ShowWarning("Unclean Shutdown Detected", rep.Headline);
    }

    private void DismissCrashBtn_Click(object sender, RoutedEventArgs e)
    {
        CrashRecoveryInspector.Acknowledge(GetLogsDirectory(), _pendingCrashKp41RecordId);
        _pendingCrashKp41RecordId = null;
        CrashRecoveryBanner.Visibility = Visibility.Collapsed;
    }

    private void CheckStaleWatchdogStateOnStartup()
    {
        IReadOnlyList<(string StatePath, WatchdogState State)> staleStates =
            WatchdogProtocol.FindStaleUnrecoveredStates(GetLogsDirectory(), Environment.ProcessId);
        if (staleStates.Count == 0) return;

        if (!Program.IsAdministrator())
        {
            string warnMsg = $"Detected {staleStates.Count} unrecovered crash-orphaned watchdog state file(s), but AorusControl is not running as Administrator. Restart as Admin to recover hardware overrides.";
            _govLogger.WriteExecutionNote($"STARTUP_CRASH_RECOVERY_NEEDS_ADMIN: {warnMsg}");
            _trayManager.ShowWarning("Admin Required for Crash Recovery", warnMsg);
            return;
        }

        var ops = new LiveFailsafeHardwareOps(_wmiReader, _wmiWriter);
        var recoveredNotes = new List<string>();
        int incompleteCount = 0;

        foreach (var (statePath, st) in staleStates)
        {
            var stepLogs = new List<string>();
            FailsafeRestoreResult restoreRes = HardwareFailsafeRestorer.Restore(st, statePath, ops, stepLogs.Add);
            recoveredNotes.AddRange(stepLogs);

            string fileName = System.IO.Path.GetFileName(statePath);
            string hbFileName = fileName.StartsWith("watchdog-state-app-", StringComparison.OrdinalIgnoreCase)
                ? "watchdog-hb-app-" + fileName["watchdog-state-app-".Length..]
                : "watchdog-hb-" + fileName["watchdog-state-".Length..];
            if (hbFileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                hbFileName = hbFileName[..^5] + ".txt";
            string hbPath = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(statePath) ?? GetLogsDirectory(), hbFileName);

            if (restoreRes.AllSucceeded)
            {
                WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            }
            else
            {
                incompleteCount++;
                WatchdogProtocol.SaveState(statePath, st with { RecoveryCompleted = false });
            }
        }

        string summary = incompleteCount == 0
            ? $"Recovered {staleStates.Count} crash-orphaned watchdog state(s): {string.Join(" | ", recoveredNotes)}"
            : $"Partially recovered {staleStates.Count} crash-orphaned watchdog state(s) ({incompleteCount} incomplete): {string.Join(" | ", recoveredNotes)}";
        _govLogger.WriteExecutionNote($"STARTUP_CRASH_RECOVERY: {summary}");
        _trayManager.ShowWarning(
            incompleteCount == 0 ? "Recovered Crash-Orphaned Hardware State" : "Incomplete Crash Recovery",
            summary);
    }

    private void CheckStaleGpuLockOnStartup()
    {
        if (!Program.IsAdministrator()) return;
        if (GpuClockController.TryRecoverStaleLockOnStartup(GpuClockController.GetDefaultMarkerPath(), out string msg))
        {
            _trayManager.ShowWarning("Recovered Stale GPU Clock Lock", msg);
            LogPowerEvent($"STARTUP_GPU_LOCK_RECOVERY: {msg}");
        }
    }

    private void InitializeCpuCapSettingsUi()
    {
        _uiInitializing = true;
        try
        {
            CpuCapConfig saved = AppSettingsStore.Load();
            AcFreq0Box.Text = saved.AcProfile.ProcFreqMaxMHz.ToString();
            AcFreq1Box.Text = saved.AcProfile.ProcFreqMax1MHz.ToString();
            DcFreq0Box.Text = saved.BatteryProfile.ProcFreqMaxMHz.ToString();
            DcFreq1Box.Text = saved.BatteryProfile.ProcFreqMax1MHz.ToString();
            GovCpuClampEBox.Text = saved.GovernorClamp.ProcFreqMaxMHz.ToString();
            GovCpuClampPBox.Text = saved.GovernorClamp.ProcFreqMax1MHz.ToString();
            GovGpuClampMHzBox.Text = saved.GpuClampMaxMHz.ToString();
            AutoReclaimPlanCheck.IsChecked = saved.AutoReclaimExternalPlan;
            RefreshBasePlanCombo(saved.BasePlanName);
        }
        finally
        {
            _uiInitializing = false;
        }
    }

    private void RefreshBasePlanCombo(string preferredName)
    {
        BasePlanCombo.Items.Clear();
        IReadOnlyList<PowerSchemeInfo> schemes = _powerCtrl.ListSchemes();
        string? match = null;
        foreach (PowerSchemeInfo s in schemes)
        {
            if (string.Equals(s.Name, WindowsPowerController.ManagedPlanName, StringComparison.OrdinalIgnoreCase))
                continue;
            BasePlanCombo.Items.Add(s.Name);
            if (string.Equals(s.Name, preferredName, StringComparison.OrdinalIgnoreCase))
                match = s.Name;
        }

        if (match != null)
            BasePlanCombo.SelectedItem = match;
        else if (BasePlanCombo.Items.Count > 0)
            BasePlanCombo.SelectedIndex = 0;
    }

    private void RegisterPowerNotifications()
    {
        if (_hwndSource == null)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                _hwndSource = HwndSource.FromHwnd(hwnd);
                _hwndSource?.AddHook(WndProc);

                Guid acdc = WindowsPowerController.GuidAcDcPowerSource;
                _powerNotifyHandle = RegisterPowerSettingNotification(hwnd, ref acdc, 0);
                _hotkeyRegistered = RegisterHotKey(hwnd, HotkeyIdMarkEvent, ModControl | ModShift | ModNoRepeat, VkM);
            }
        }

        if (_powerEventListener == null)
        {
            _powerEventListener = new PowerEventListener();
            _powerEventListener.PowerSourceChanged += (onAc, src) =>
                Dispatcher.BeginInvoke(() => EvaluateManagedPowerPlan($"PowerListener:{src}->{(onAc ? "AC" : "DC")}", PowerEventKind.AcDcChange));
            _powerEventListener.SystemResumed += src =>
                Dispatcher.BeginInvoke(() =>
                {
                    _coordinator.Governor.ResetTrendBuffersOnResume();
                    _pendingResumeResync = true;
                    EvaluateManagedPowerPlan($"PowerListener_Resume:{src}", PowerEventKind.WakeResume);
                });
            _powerEventListener.SystemSuspended += src =>
                Dispatcher.BeginInvoke(() => LogPowerEvent($"SUSPEND detected via {src}"));
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == HotkeyIdMarkEvent)
        {
            handled = true;
            Dispatcher.BeginInvoke(QueueEventMark);
            return IntPtr.Zero;
        }

        if (msg == WmPowerBroadcast)
        {
            int ev = wParam.ToInt32();
            if (ev == PbtApmSuspend)
            {
                LogPowerEvent("SUSPEND detected via WM_POWERBROADCAST(0x4)");
            }
            else if (ev is PbtApmResumeSuspend or PbtApmResumeAutomatic)
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _coordinator.Governor.ResetTrendBuffersOnResume();
                    _pendingResumeResync = true;
                    EvaluateManagedPowerPlan($"WM_POWERBROADCAST(0x{ev:X})", PowerEventKind.WakeResume);
                });
            }
            else if (ev is PbtApmPowerStatusChange or PbtPowerSettingChange)
            {
                Dispatcher.BeginInvoke(() => EvaluateManagedPowerPlan($"WM_POWERBROADCAST(0x{ev:X})", PowerEventKind.PowerStatusChange));
            }
        }
        return IntPtr.Zero;
    }

    private void UpdateAdminBadge(bool isAdmin)
    {
        if (isAdmin)
        {
            AdminBadge.Background = new SolidColorBrush(WpfColor.FromRgb(18, 54, 36));
            AdminBadge.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(34, 197, 94));
            AdminBadgeText.Foreground = new SolidColorBrush(WpfColor.FromRgb(74, 222, 128));
            AdminBadgeText.Text = "ADMIN";
            RelaunchAdminBtn.Visibility = Visibility.Collapsed;
            ChargeControlPanel.IsEnabled = true;
            EnableGovActionsCheck.IsEnabled = true;
        }
        else
        {
            AdminBadgeText.Text = "NON-ADMIN";
            RelaunchAdminBtn.Visibility = Visibility.Visible;
            ChargeControlPanel.IsEnabled = false;
            EnableGovActionsCheck.IsEnabled = false;
            ChargeWriteStatusText.Text = "Run as Admin to write battery charge settings";
            ChargeWriteStatusText.Foreground = new SolidColorBrush(WpfColor.FromRgb(251, 191, 36));
        }
    }

    private void PollOnce()
    {
        if (_pollInProgress) return;
        _pollInProgress = true;
        try
        {
            PollOnceCore();
        }
        finally
        {
            _pollInProgress = false;
        }
    }

    private void PollOnceCore()
    {
        DateTime nowUtc = DateTime.UtcNow;
        double gapSeconds = (nowUtc - _lastPollUtc).TotalSeconds;
        _lastPollUtc = nowUtc;

        double pollSec = Math.Max(1.0, _pollTimer.Interval.TotalSeconds);
        bool wakeGapDetected = gapSeconds >= Math.Max(15.0, pollSec * 4.0);
        bool doResumeResync = wakeGapDetected || _pendingResumeResync;
        _pendingResumeResync = false;

        if (_managingPowerPlan)
        {
            PowerEventKind pollKind = doResumeResync ? PowerEventKind.WakeResume : PowerEventKind.Poll;
            string pollReason = doResumeResync ? $"WakeResume(gap={gapSeconds:F1}s)" : "poll";
            EvaluateManagedPowerPlan(pollReason, pollKind);
        }

        if (!string.IsNullOrEmpty(_tugOfWarWarningText) && nowUtc >= _tugOfWarExpiresUtc)
        {
            _tugOfWarWarningText = null;
            _tugOfWarNotified = false;
        }

        EcTelemetry ec = _wmiReader.ReadSnapshot();
        GpuTelemetry gpu = PollNvmlCheck.IsChecked == true
            ? _nvmlReader.ReadSnapshot()
            : new GpuTelemetry { IsAvailable = false, Error = "NVML polling paused" };
        PowerPlanTelemetry power = _powerReader.ReadSnapshot();
        CpuClockTelemetry cpuClocks = _clockReader.ReadSnapshot();
        HwinfoTelemetry hwinfo = _hwinfoReader.ReadSnapshot();
        CompanionAppsStatus companionApps = _companionDetector.GetSnapshot(nowUtc);

        // Guard alarms, dynamic thermal floor, and fan-drift checks ALWAYS see un-mocked real sensors
        var (state, msg) = _thermalGuard.Evaluate(ec, gpu, hwinfo);
        var (govEc, govGpu, govHwinfo) = _simOverride.ApplyForGovernor(ec, gpu, hwinfo, _simOverride.Enabled ? _simTickCount++ : 0);

        CoordinatorTickResult tickRes = _coordinator.Tick(
            nowUtc,
            ec,
            gpu,
            hwinfo,
            govEc,
            govGpu,
            govHwinfo,
            power.OnAcPower ?? true,
            companionApps.GccRunning,
            doResumeResync);

        if (tickRes.WatchdogDiedUnexpectedly)
        {
            HandleUnexpectedWatchdogExit(tickRes.ReconcileResult);
        }
        else if (!string.IsNullOrEmpty(tickRes.WatchdogStartError))
        {
            _govAlertWarningText = $"Watchdog unavailable — hardware writes blocked: {tickRes.WatchdogStartError}";
            LogPowerEvent($"[WATCHDOG_BLOCKED] {tickRes.WatchdogStartError}");
        }
        else
        {
            if (tickRes.ResumeResult != null)
                RecordExecutionResult(tickRes.ResumeResult);
            RecordExecutionResult(tickRes.ReconcileResult);
        }

        GovernorEvaluation govEval = tickRes.GovernorEval;
        _govLogger.WriteIfRelevant(govEval, ec, gpu);

        string? mark = _pendingEventMark;
        _pendingEventMark = null;

        var snapshot = new TelemetrySnapshot
        {
            TimestampUtc = nowUtc,
            TimestampLocal = nowUtc.ToLocalTime(),
            Ec = ec,
            Gpu = gpu,
            Power = power,
            CpuClocks = cpuClocks,
            Hwinfo = hwinfo,
            CompanionApps = companionApps,
            EventMark = mark,
            GuardState = state,
            GuardMessage = msg,
            Governor = govEval
        };

        if (_csvLogger.IsLogging)
            _csvLogger.Write(snapshot);

        if (_history.Count >= MaxTrendSamples)
            _history.RemoveAt(0);
        _history.Add(snapshot);

        UpdateUi(snapshot);
        _trayManager.UpdateTelemetry(snapshot, _csvLogger.IsLogging);

        if (ec.IsAvailable && !_curveLoaded)
            RefreshFanCurve();

        Interlocked.Exchange(ref _lastPollCompletedUtcTicks, DateTime.UtcNow.Ticks);
        Interlocked.Exchange(ref _heartbeatStallLogged, 0);
        TouchPowerWatchdogHeartbeat();
    }

    private void UpdateUi(TelemetrySnapshot s)
    {
        // Header power plan
        string acLabel = s.Power.OnAcPower.HasValue ? (s.Power.OnAcPower.Value ? "AC" : "DC") : "?";
        string capLabel = s.Power.PcoreMaxFreqMHz.HasValue || s.Power.EcoreMaxFreqMHz.HasValue
            ? $" (P:{s.Power.PcoreMaxFreqMHz ?? 0} / E:{s.Power.EcoreMaxFreqMHz ?? 0} MHz)"
            : "";
        PowerPlanText.Text = $"Plan: {s.Power.ActivePlanName ?? "--"} [{acLabel}]{capLabel}";

        // CPU
        CpuTempText.Text = s.Ec.CpuTempC.HasValue ? $"{s.Ec.CpuTempC} °C" : "-- °C";
        CpuTempText.Foreground = TempBrush(s.Ec.CpuTempC, _thermalGuard.CpuWarnC, _thermalGuard.CpuCutoffC);
        CpuPeakText.Text = _thermalGuard.PeakCpuC.HasValue ? $"Peak: {_thermalGuard.PeakCpuC} °C" : "Peak: -- °C";
        string pkgText = s.Hwinfo.IsAvailable && s.Hwinfo.CpuPackageTempC.HasValue
            ? $"Pkg:{s.Hwinfo.CpuPackageTempC:F0}C/{s.Hwinfo.CpuPackagePowerW?.ToString("F0") ?? "--"}W"
            : "Pkg:--";
        string clkText = s.CpuClocks.IsAvailable
            ? $"P:{s.CpuClocks.PcoreMaxMHz ?? 0}/E:{s.CpuClocks.EcoreMaxMHz ?? 0}"
            : "Clks:--";
        CpuHwinfoText.Text = $"{pkgText} | {clkText}";
        FixedSpeedText.Text = $"Fixed Setting: {FmtOpt(s.Ec.FixedFanSpeed)}/229";
        EcStatusText.Text = s.Ec.IsAvailable ? "EC: Connected (GB_WMIACPI_Get)" : $"EC: {s.Ec.Error}";
        EcStatusText.Foreground = s.Ec.IsAvailable
            ? new SolidColorBrush(WpfColor.FromRgb(74, 222, 128))
            : new SolidColorBrush(WpfColor.FromRgb(251, 191, 36));

        // GPU
        int? gpuTemp = s.Gpu.TempC ?? s.Ec.GpuTempC;
        if (gpuTemp.HasValue)
        {
            GpuTempText.Text = $"{gpuTemp} °C";
            GpuTempText.Foreground = TempBrush(gpuTemp, _thermalGuard.GpuWarnC, _thermalGuard.GpuCutoffC);
        }
        else if (s.Ec.GpuTempSleeping)
        {
            GpuTempText.Text = "Sleeping";
            GpuTempText.Foreground = new SolidColorBrush(WpfColor.FromRgb(148, 163, 184));
        }
        else
        {
            GpuTempText.Text = "-- °C";
            GpuTempText.Foreground = TempBrush(null, _thermalGuard.GpuWarnC, _thermalGuard.GpuCutoffC);
        }

        GpuHotspotText.Text = s.Hwinfo.IsAvailable && s.Hwinfo.GpuHotspotTempC.HasValue
            ? $"Hotspot: {s.Hwinfo.GpuHotspotTempC:F1} °C ({s.Hwinfo.ThrottleSummary})"
            : "Hotspot: -- (enable HWiNFO SHM)";

        if (s.Gpu.PowerWatts.HasValue)
        {
            GpuPowerText.Text = $"Power: {s.Gpu.PowerWatts:F1} / {s.Gpu.EnforcedPowerLimitWatts?.ToString("F1") ?? "--"} W";
        }
        else if (s.Gpu.RejectedPowerWatts.HasValue)
        {
            GpuPowerText.Text = $"Power: -- (filtered {s.Gpu.RejectedPowerWatts:F0}W outlier)";
        }
        else
        {
            GpuPowerText.Text = $"Power: -- ({s.Gpu.Error ?? "N/A"})";
        }
        GpuClockText.Text = s.Gpu.GraphicsClockMHz.HasValue
            ? $"Clk: {s.Gpu.GraphicsClockMHz}/{s.Gpu.MemoryClockMHz ?? 0} MHz | P{s.Gpu.PState?.ToString() ?? "-"}"
            : "Clk: -- / -- MHz | P--";
        GpuThrottleText.Text = $"Throttle: {s.Gpu.ThrottleReasonsSummary ?? "--"}";

        // Fans
        FanRpmText.Text = $"{FmtOpt(s.Ec.Fan1Rpm)} / {FmtOpt(s.Ec.Fan2Rpm)} RPM";
        FanDutyText.Text = $"Duty: {FmtOpt(s.Ec.CpuFanDutyRaw)} ({s.Ec.CpuFanDutyPct?.ToString("F0") ?? "--"}%) | {FmtOpt(s.Ec.GpuFanDutyRaw)} ({s.Ec.GpuFanDutyPct?.ToString("F0") ?? "--"}%)";
        FanModeText.Text = $"Mode: {s.Ec.InferredFanMode}";
        FanPeakText.Text = $"Peak RPM: {FmtOpt(_thermalGuard.PeakFan1Rpm)} / {FmtOpt(_thermalGuard.PeakFan2Rpm)}";

        // Battery & flags
        string battStr = s.Power.BatteryPercent.HasValue ? $"{s.Power.BatteryPercent}%" : (s.Ec.BatteryRsoc.HasValue ? $"{s.Ec.BatteryRsoc}%" : "--%");
        BatteryText.Text = $"{battStr} ({acLabel})";
        if (s.Power.BatteryRateWatts.HasValue)
        {
            string drainWarn = s.Power.IsDrainingOnAc
                ? " [DRAIN ON AC!]"
                : (s.Power.IsBatterySignFlipSuspected ? " [EC sign-flip]" : "");
            BatteryRateText.Text = $"Rate: {s.Power.BatteryRateWatts:+0.0;-0.0;0.0} W{drainWarn}";
            BatteryRateText.Foreground = s.Power.IsDrainingOnAc
                ? new SolidColorBrush(WpfColor.FromRgb(248, 113, 113))
                : (s.Power.IsBatterySignFlipSuspected
                    ? new SolidColorBrush(WpfColor.FromRgb(251, 191, 36))
                    : new SolidColorBrush(WpfColor.FromRgb(184, 196, 217)));
        }
        else
        {
            BatteryRateText.Text = "Rate: -- W";
            BatteryRateText.Foreground = new SolidColorBrush(WpfColor.FromRgb(184, 196, 217));
        }
        ChargeModeText.Text = $"Charge: {GigabyteWmiWriter.FormatChargeMode(s.Ec.ChargePolicy, s.Ec.ChargeStop)}";
        ChargePolicyText.Text = $"Policy: {FmtOpt(s.Ec.ChargePolicy)} | Stop: {FmtOpt(s.Ec.ChargeStop)}%";
        FlagsRow1Text.Text = $"Auto:{FmtOpt(s.Ec.AutoFanStatus)} Fix:{FmtOpt(s.Ec.FixedFanStatus)} Step:{FmtOpt(s.Ec.StepFanStatus)} NvTgt:{FmtOpt(s.Ec.NvThermalTarget)}";
        FlagsRow2Text.Text = $"Dyn:{FmtOpt(s.Ec.DynamicBoostStatus)} AI:{FmtOpt(s.Ec.AiBoostStatus)}";

        if (!_chargeSliderSynced && s.Ec.IsAvailable && s.Ec.ChargeStop.HasValue)
        {
            _chargeSliderSynced = true;
            int clamped = Math.Clamp(s.Ec.ChargeStop.Value, GigabyteWmiWriter.MinChargeStopPercent, GigabyteWmiWriter.MaxChargeStopPercent);
            ChargeLimitSlider.Value = clamped;
            ChargeSliderText.Text = $"{clamped}%";
        }

        // Governor panel (Stage 2 Log-Only)
        if (s.Governor is { } gov)
        {
            UpdateGovernorPanel(gov);
        }

        // Alert banner (never drops _govAlertWarningText, _externalPlanWarningText, or Simulation Blindness warning)
        if (s.GuardState == GuardState.Cutoff && _lastGuardState != GuardState.Cutoff)
            _guardCutoffMuted = false;
        _lastGuardState = s.GuardState;

        var extraWarnings = new List<string>();
        if (!string.IsNullOrEmpty(_govAlertWarningText))
            extraWarnings.Add(_govAlertWarningText);
        if (!string.IsNullOrEmpty(_tugOfWarWarningText))
            extraWarnings.Add(_tugOfWarWarningText);
        if (!string.IsNullOrEmpty(_externalPlanWarningText))
            extraWarnings.Add(_externalPlanWarningText);
        if (_simOverride.Enabled)
            extraWarnings.Add("SIMULATION ACTIVE — GOVERNOR BLIND TO REAL TEMPS");
        string suffix = extraWarnings.Count > 0 ? $" | {string.Join(" | ", extraWarnings)}" : string.Empty;

        if (s.GuardState == GuardState.Cutoff || s.Governor?.State is GovernorState.Clamp or GovernorState.SensorFault)
        {
            AlertBanner.Visibility = Visibility.Visible;
            if (s.GuardState == GuardState.Cutoff)
            {
                // Latched cutoff keeps flashing banner + taskbar continuously until explicitly acknowledged
                _cutoffFlashHigh = !_cutoffFlashHigh;
                AlertBanner.Background = new SolidColorBrush(_cutoffFlashHigh
                    ? WpfColor.FromRgb(153, 27, 27)
                    : WpfColor.FromRgb(69, 21, 27));
                AlertBanner.BorderBrush = new SolidColorBrush(_cutoffFlashHigh
                    ? WpfColor.FromRgb(254, 202, 202)
                    : WpfColor.FromRgb(239, 68, 68));
                SetTaskbarFlash(true);
            }
            else
            {
                _cutoffFlashHigh = false;
                AlertBanner.Background = new SolidColorBrush(WpfColor.FromRgb(69, 21, 27));
                AlertBanner.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(239, 68, 68));
                SetTaskbarFlash(false);
            }

            string coreMsg = s.GuardState == GuardState.Cutoff
                ? s.GuardMessage
                : $"{s.Governor!.ActionSummary}: {s.Governor.Reason}";
            AlertBannerText.Text = coreMsg + suffix;

            bool isMuted = s.GuardState == GuardState.Cutoff ? _guardCutoffMuted : _govAlertMuted;
            if (!isMuted && (DateTime.UtcNow - _lastAlarmBeepUtc).TotalSeconds >= 3)
            {
                _lastAlarmBeepUtc = DateTime.UtcNow;
                SystemSounds.Exclamation.Play();
            }
        }
        else if (s.GuardState == GuardState.Warning || s.Governor?.State == GovernorState.Warning)
        {
            _cutoffFlashHigh = false;
            SetTaskbarFlash(false);
            AlertBanner.Visibility = Visibility.Visible;
            AlertBanner.Background = new SolidColorBrush(WpfColor.FromRgb(66, 46, 15));
            AlertBanner.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(245, 158, 11));
            string coreMsg = s.GuardState == GuardState.Warning
                ? s.GuardMessage
                : $"{s.Governor!.ActionSummary}: {s.Governor.Reason}";
            AlertBannerText.Text = coreMsg + suffix;
        }
        else if (!string.IsNullOrEmpty(_govAlertWarningText))
        {
            _cutoffFlashHigh = false;
            SetTaskbarFlash(false);
            AlertBanner.Visibility = Visibility.Visible;
            AlertBanner.Background = new SolidColorBrush(WpfColor.FromRgb(69, 21, 27));
            AlertBanner.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(239, 68, 68));
            AlertBannerText.Text = string.Join(" | ", extraWarnings);
        }
        else if (extraWarnings.Count > 0)
        {
            _cutoffFlashHigh = false;
            SetTaskbarFlash(false);
            AlertBanner.Visibility = Visibility.Visible;
            AlertBanner.Background = new SolidColorBrush(WpfColor.FromRgb(66, 46, 15));
            AlertBanner.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(245, 158, 11));
            AlertBannerText.Text = string.Join(" | ", extraWarnings);
        }
        else
        {
            _cutoffFlashHigh = false;
            SetTaskbarFlash(false);
            AlertBanner.Visibility = Visibility.Collapsed;
        }

        // CSV status
        LogStatusText.Text = _csvLogger.IsLogging
            ? $"CSV: {_csvLogger.RowCount} rows -> {System.IO.Path.GetFileName(_csvLogger.FilePath)}"
            : "CSV: Idle";

        RenderTrendChart();
        WriteTestControlStatus(s);
    }

    private void RenderTrendChart()
    {
        TrendCanvas.Children.Clear();
        double w = TrendCanvas.ActualWidth;
        double h = TrendCanvas.ActualHeight;
        if (w < 40 || h < 40) return;

        // Horizontal reference lines (30C..100C mapped to height)
        const double minTemp = 30.0;
        const double maxTemp = 105.0;

        foreach (int t in new[] { 40, 60, 80, _thermalGuard.GpuCutoffC, _thermalGuard.CpuCutoffC })
        {
            double y = h - (Math.Clamp(t, minTemp, maxTemp) - minTemp) / (maxTemp - minTemp) * h;
            bool isCut = t == _thermalGuard.GpuCutoffC || t == _thermalGuard.CpuCutoffC;
            var line = new Line
            {
                X1 = 0,
                X2 = w,
                Y1 = y,
                Y2 = y,
                Stroke = new SolidColorBrush(isCut ? WpfColor.FromArgb(140, 239, 68, 68) : WpfColor.FromArgb(45, 148, 163, 184)),
                StrokeThickness = 1,
                StrokeDashArray = isCut ? new DoubleCollection([4, 4]) : null
            };
            TrendCanvas.Children.Add(line);

            var lbl = new TextBlock
            {
                Text = $"{t}°C",
                FontSize = 10,
                Foreground = new SolidColorBrush(isCut ? WpfColor.FromRgb(248, 113, 113) : WpfColor.FromRgb(100, 116, 139))
            };
            Canvas.SetLeft(lbl, 4);
            Canvas.SetTop(lbl, Math.Max(0, y - 14));
            TrendCanvas.Children.Add(lbl);
        }

        if (_history.Count < 2) return;

        var cpuLine = new Polyline { Stroke = new SolidColorBrush(WpfColor.FromRgb(56, 189, 248)), StrokeThickness = 2 };
        var gpuLine = new Polyline { Stroke = new SolidColorBrush(WpfColor.FromRgb(74, 222, 128)), StrokeThickness = 2 };
        var pwrLine = new Polyline { Stroke = new SolidColorBrush(WpfColor.FromRgb(251, 191, 36)), StrokeThickness = 1.5, Opacity = 0.85 };

        int count = _history.Count;
        for (int i = 0; i < count; i++)
        {
            double x = count == 1 ? 0 : i * (w / (MaxTrendSamples - 1));
            TelemetrySnapshot s = _history[i];

            if (s.Ec.CpuTempC.HasValue)
            {
                double y = h - (Math.Clamp(s.Ec.CpuTempC.Value, minTemp, maxTemp) - minTemp) / (maxTemp - minTemp) * h;
                cpuLine.Points.Add(new WpfPoint(x, y));
            }

            int? gt = s.Gpu.TempC ?? s.Ec.GpuTempC;
            if (gt.HasValue)
            {
                double y = h - (Math.Clamp(gt.Value, minTemp, maxTemp) - minTemp) / (maxTemp - minTemp) * h;
                gpuLine.Points.Add(new WpfPoint(x, y));
            }

            if (s.Gpu.PowerWatts.HasValue)
            {
                double y = h - (Math.Clamp(s.Gpu.PowerWatts.Value, 0, 140.0) / 140.0) * h;
                pwrLine.Points.Add(new WpfPoint(x, y));
            }
        }

        TrendCanvas.Children.Add(pwrLine);
        TrendCanvas.Children.Add(gpuLine);
        TrendCanvas.Children.Add(cpuLine);
    }

    private void RefreshFanCurve()
    {
        IReadOnlyList<FanCurvePoint> curve = _wmiReader.ReadFanCurve(out string? error);
        if (curve.Count > 0)
        {
            FanCurveGrid.ItemsSource = curve;
            _curveLoaded = true;
        }
        else if (!string.IsNullOrEmpty(error))
        {
            FanCurveGrid.ItemsSource = null;
        }
    }

    private void ApplyThresholdsBtn_Click(object sender, RoutedEventArgs e) => ApplyGuardInputs(writeBackToUi: true);

    private void ThresholdBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && !_uiInitializing)
            ApplyGuardInputs(writeBackToUi: true);
    }

    private void ThresholdBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter && IsLoaded && !_uiInitializing)
            ApplyGuardInputs(writeBackToUi: true);
    }

    private void ApplyGuardInputs(bool writeBackToUi = false)
    {
        int cpuCut = int.TryParse(CpuCutoffBox.Text, out int vCpuCut) ? Math.Clamp(vCpuCut, 50, 110) : _thermalGuard.CpuCutoffC;
        _thermalGuard.CpuCutoffC = cpuCut;
        _thermalGuard.CpuWarnC = Math.Max(40, cpuCut - 4);

        int gpuCut = int.TryParse(GpuCutoffBox.Text, out int vGpuCut) ? Math.Clamp(vGpuCut, 50, 100) : _thermalGuard.GpuCutoffC;
        _thermalGuard.GpuCutoffC = gpuCut;
        _thermalGuard.GpuWarnC = Math.Max(40, gpuCut - 3);

        GovernorConfig cur = _coordinator.Governor.Config;
        int cs = Math.Clamp(int.TryParse(GovCpuStepBox.Text, out int vcs) ? vcs : cur.CpuStepDownC, 40, 95);
        int cw = Math.Clamp(int.TryParse(GovCpuWarnBox.Text, out int vcw) ? vcw : cur.CpuWarnC, cs + 2, 102);
        int cc = Math.Clamp(int.TryParse(GovCpuClampBox.Text, out int vcc) ? vcc : cur.CpuClampC, cw + 2, 105);

        int gs = Math.Clamp(int.TryParse(GovGpuStepBox.Text, out int vgs) ? vgs : cur.GpuStepDownC, 40, 88);
        int gw = Math.Clamp(int.TryParse(GovGpuWarnBox.Text, out int vgw) ? vgw : cur.GpuWarnC, gs + 2, 92);
        int gc = Math.Clamp(int.TryParse(GovGpuClampBox.Text, out int vgc) ? vgc : cur.GpuClampC, gw + 2, 95);

        if (writeBackToUi)
        {
            CpuCutoffBox.Text = cpuCut.ToString();
            GpuCutoffBox.Text = gpuCut.ToString();
            GovCpuStepBox.Text = cs.ToString();
            GovCpuWarnBox.Text = cw.ToString();
            GovCpuClampBox.Text = cc.ToString();
            GovGpuStepBox.Text = gs.ToString();
            GovGpuWarnBox.Text = gw.ToString();
            GovGpuClampBox.Text = gc.ToString();
        }

        _coordinator.UpdateGovernorThresholds(cur with
        {
            CpuWarnC = cw,
            CpuClampC = cc,
            CpuStepDownC = cs,
            GpuWarnC = gw,
            GpuClampC = gc,
            GpuStepDownC = gs,
            LogOnly = !_coordinator.IsGovernorArmed
        });
    }

    private void UpdateGovernorPanel(GovernorEvaluation gov)
    {
        UpdateGovernorModeVisuals(_coordinator.IsGovernorArmed);
        GovOverridesText.Text = $"Overrides: {_coordinator.ActiveOverridesSummary}";
        GovOverridesText.Foreground = _coordinator.Reconciler.HasAnyOwnedOverride
            ? new SolidColorBrush(WpfColor.FromRgb(251, 191, 36))
            : new SolidColorBrush(WpfColor.FromRgb(148, 163, 184));

        GovStateText.Text = gov.StateDisplayName;
        (WpfColor bg, WpfColor brd, WpfColor fg) = gov.State switch
        {
            GovernorState.Warning => (WpfColor.FromRgb(66, 46, 15), WpfColor.FromRgb(245, 158, 11), WpfColor.FromRgb(251, 191, 36)),
            GovernorState.Clamp => (WpfColor.FromRgb(69, 21, 27), WpfColor.FromRgb(239, 68, 68), WpfColor.FromRgb(248, 113, 113)),
            GovernorState.SensorFault => (WpfColor.FromRgb(69, 21, 27), WpfColor.FromRgb(239, 68, 68), WpfColor.FromRgb(254, 202, 202)),
            _ => (WpfColor.FromRgb(18, 54, 36), WpfColor.FromRgb(34, 197, 94), WpfColor.FromRgb(74, 222, 128))
        };
        GovStateBadge.Background = new SolidColorBrush(bg);
        GovStateBadge.BorderBrush = new SolidColorBrush(brd);
        GovStateText.Foreground = new SolidColorBrush(fg);

        AckFaultBtn.Visibility = gov.State == GovernorState.SensorFault ? Visibility.Visible : Visibility.Collapsed;
        GovActionText.Text = gov.IntendedAction != GovernorAction.None
            ? $"{gov.ActionSummary} -- {gov.Reason}"
            : gov.Reason;

        string cF = gov.Cpu.FilteredTempC?.ToString("F1") ?? "--";
        string cS = gov.Cpu.SlopeCPerSec.HasValue ? gov.Cpu.SlopeCPerSec.Value.ToString("+0.00;-0.00;0.00") : "--";
        string cP = gov.Cpu.ProjectedTempC?.ToString("F1") ?? "--";
        string gF = gov.Gpu.FilteredTempC?.ToString("F1") ?? "--";
        string gS = gov.Gpu.SlopeCPerSec.HasValue ? gov.Gpu.SlopeCPerSec.Value.ToString("+0.00;-0.00;0.00") : "--";
        string gP = gov.Gpu.ProjectedTempC?.ToString("F1") ?? "--";
        int hSec = _coordinator.Governor.Config.ProjectionHorizonSec;
        string gpuTrendSeg = gov.GpuAsleep ? "GPU:ASLEEP" : $"GPU filt:{gF}°C slp:{gS}°/s p{hSec}:{gP}°C";
        GovTrendText.Text = $"[{gov.PowerSourceLabel}] CPU filt:{cF}°C slp:{cS}°/s p{hSec}:{cP}°C | {gpuTrendSeg}";

        GovLogStatusText.Text = _govLogger.IsLogging
            ? $"GovLog: {_govLogger.EntryCount} entries"
            : "GovLog: Off";
    }

    private void ToggleCsvLogging()
    {
        if (_csvLogger.IsLogging)
        {
            string? completedCsv = _csvLogger.FilePath;
            _csvLogger.Stop();
            ToggleLogBtn.Content = "Start CSV Log";
            if (!string.IsNullOrEmpty(completedCsv) && File.Exists(completedCsv))
            {
                try
                {
                    SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(completedCsv, _coordinator.Governor.Config);
                    var (mdPath, _) = SessionAnalyzer.SaveReport(rep);
                    LogStatusText.Text = $"Summary saved: {System.IO.Path.GetFileName(mdPath)}";
                    System.Windows.MessageBox.Show(
                        this,
                        SessionAnalyzer.FormatMarkdownReport(rep),
                        "Stage 4 Session Summary",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }
                catch (Exception ex)
                {
                    LogStatusText.Text = $"Summary error: {ex.Message}";
                    return;
                }
            }
        }
        else
        {
            string logsDir = GetLogsDirectory();
            string file = System.IO.Path.Combine(logsDir, $"telemetry-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            _csvLogger.Start(file);
            _eventMarkCount = 0;
            MarkCountText.Text = "Marks: 0";
            ToggleLogBtn.Content = "Stop CSV Log";
        }
        LogStatusText.Text = _csvLogger.IsLogging
            ? $"CSV: {_csvLogger.RowCount} rows -> {System.IO.Path.GetFileName(_csvLogger.FilePath)}"
            : "CSV: Idle";
    }

    private void Stage4AlarmBtn_Click(object sender, RoutedEventArgs e)
    {
        CpuCutoffBox.Text = "88";
        GpuCutoffBox.Text = "82";
        ApplyGuardInputs(writeBackToUi: true);
    }

    private void MarkEventBtn_Click(object sender, RoutedEventArgs e) => QueueEventMark();

    private void QueueEventMark()
    {
        string tag = EventMarkBox.Text.Trim();
        if (string.IsNullOrEmpty(tag))
            tag = "MARK";

        _pendingEventMark = tag;
        _eventMarkCount++;
        MarkCountText.Text = $"Marks: {_eventMarkCount} ({tag})";
        SystemSounds.Asterisk.Play();
    }

    private void AnalyzeSessionBtn_Click(object sender, RoutedEventArgs e)
    {
        string logsDir = GetLogsDirectory();
        string? targetCsv = _csvLogger.IsLogging
            ? _csvLogger.FilePath
            : Directory.GetFiles(logsDir, "telemetry-*.csv")
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTime)
                .FirstOrDefault()?.FullName;

        if (string.IsNullOrEmpty(targetCsv) || !File.Exists(targetCsv))
        {
            System.Windows.MessageBox.Show(this, "No telemetry-*.csv found in logs directory.", "Stage 4 Analyzer", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(targetCsv, _coordinator.Governor.Config);
        var (mdPath, _) = SessionAnalyzer.SaveReport(rep);
        LogStatusText.Text = $"Summary saved: {System.IO.Path.GetFileName(mdPath)}";
        System.Windows.MessageBox.Show(this, SessionAnalyzer.FormatMarkdownReport(rep), "Stage 4 Session Summary", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static string GetLogsDirectory()
    {
        string dir = System.IO.Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static SolidColorBrush TempBrush(int? temp, int warn, int cut)
    {
        if (!temp.HasValue) return new SolidColorBrush(WpfColor.FromRgb(243, 247, 253));
        if (temp.Value >= cut) return new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));
        if (temp.Value >= warn) return new SolidColorBrush(WpfColor.FromRgb(251, 191, 36));
        return new SolidColorBrush(WpfColor.FromRgb(243, 247, 253));
    }

    private static string FmtOpt(int? val) => val?.ToString() ?? "--";

    private void RelaunchAdminBtn_Click(object sender, RoutedEventArgs e)
    {
        string? exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;

        try
        {
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            ExitApplication();
        }
        catch (Win32Exception)
        {
            // User declined UAC prompt
        }
    }

    private void IntervalCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IntervalCombo.SelectedItem is ComboBoxItem item && int.TryParse(item.Tag?.ToString(), out int ms))
        {
            if (_coordinator != null && _coordinator.IsGovernorArmed && ms > 2000)
            {
                IntervalCombo.SelectedIndex = 1; // Cap at 2s while armed
                _pollTimer.Interval = TimeSpan.FromMilliseconds(2000);
                _govAlertWarningText = "Poll interval capped at 2s while Governor Actions are armed.";
                return;
            }
            _pollTimer.Interval = TimeSpan.FromMilliseconds(ms);
        }
    }

    private void RefreshCurveBtn_Click(object sender, RoutedEventArgs e) => RefreshFanCurve();
    private void ToggleLogBtn_Click(object sender, RoutedEventArgs e) => ToggleCsvLogging();

    private void MuteAlarmBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_lastGuardState == GuardState.Cutoff)
            _guardCutoffMuted = true;
        else
            _govAlertMuted = true;
    }

    private void AckCutoffBtn_Click(object sender, RoutedEventArgs e)
    {
        _thermalGuard.ResetCutoff();
        _guardCutoffMuted = false;
        _govAlertMuted = false;
        _cutoffFlashHigh = false;
        SetTaskbarFlash(false);
        AlertBanner.Visibility = Visibility.Collapsed;
    }

    private void SetTaskbarFlash(bool active)
    {
        if (active == _taskbarFlashing)
            return;

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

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

    private void AckFaultBtn_Click(object sender, RoutedEventArgs e)
    {
        _coordinator.Governor.AcknowledgeFault();
        PollOnce();
    }

    private void ToggleGovLogBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_govLogger.IsLogging)
        {
            _govLogger.Stop();
            ToggleGovLogBtn.Content = "Start Gov Log";
        }
        else
        {
            ApplyGuardInputs();
            string file = System.IO.Path.Combine(GetLogsDirectory(), $"governor-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            _govLogger.Start(file, _coordinator.Governor.Config);
            ToggleGovLogBtn.Content = "Stop Gov Log";
        }
        GovLogStatusText.Text = _govLogger.IsLogging
            ? $"GovLog: {_govLogger.EntryCount} entries"
            : "GovLog: Off";
    }

    private void OpenLogsBtn_Click(object sender, RoutedEventArgs e)
    {
        string dir = GetLogsDirectory();
        Process.Start(new ProcessStartInfo("explorer.exe", dir) { UseShellExecute = true });
    }

    private void ResetPeaksBtn_Click(object sender, RoutedEventArgs e) => _thermalGuard.ResetPeaks();
    private void TrendCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => RenderTrendChart();
    private void ExitBtn_Click(object sender, RoutedEventArgs e) => ExitApplication();

    private CpuCapConfig ReadCpuCapConfigFromUi()
    {
        int ac0 = int.TryParse(AcFreq0Box.Text, out int v0) ? Math.Max(0, v0) : 2800;
        int ac1 = int.TryParse(AcFreq1Box.Text, out int v1) ? Math.Max(0, v1) : 3600;
        int dc0 = int.TryParse(DcFreq0Box.Text, out int v2) ? Math.Max(0, v2) : 2200;
        int dc1 = int.TryParse(DcFreq1Box.Text, out int v3) ? Math.Max(0, v3) : 2800;
        int clpE = int.TryParse(GovCpuClampEBox.Text, out int ce) ? ce : 2000;
        int clpP = int.TryParse(GovCpuClampPBox.Text, out int cp) ? cp : 2400;
        CpuFreqCapProfile safeClamp = WindowsPowerController.SanitizeGovernorClampCaps(new CpuFreqCapProfile(clpE, clpP));
        string basePlan = BasePlanCombo.SelectedItem?.ToString() ?? WindowsPowerController.DefaultBasePlanName;
        return new CpuCapConfig
        {
            BasePlanName = basePlan,
            AcProfile = new CpuFreqCapProfile(ac0, ac1),
            BatteryProfile = new CpuFreqCapProfile(dc0, dc1),
            GovernorClamp = safeClamp,
            GpuClampMaxMHz = ReadGpuClampMaxMHz(),
            AutoReclaimExternalPlan = AutoReclaimPlanCheck.IsChecked == true
        };
    }

    private int ReadGpuClampMaxMHz()
    {
        int raw = int.TryParse(GovGpuClampMHzBox.Text, out int v)
            ? v
            : GpuClockController.DefaultGovernorClampMaxMHz;
        return GpuClockController.SanitizeGovernorClampMaxMHz(raw);
    }

    private CpuCapConfig SaveCurrentCpuSettings()
    {
        CpuCapConfig cfg = ReadCpuCapConfigFromUi();
        GovCpuClampEBox.Text = cfg.GovernorClamp.ProcFreqMaxMHz.ToString();
        GovCpuClampPBox.Text = cfg.GovernorClamp.ProcFreqMax1MHz.ToString();
        GovGpuClampMHzBox.Text = cfg.GpuClampMaxMHz.ToString();
        AppSettingsStore.Save(cfg);
        _coordinator.UpdateSettings(_coordinator.Settings.WithMergedLegacyCpuCapConfig(cfg), persist: false);
        return cfg;
    }

    private void BasePlanCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_uiInitializing || !IsLoaded) return;
        CpuCapConfig cfg = SaveCurrentCpuSettings();
        LogPowerEvent($"BasePlan setting changed to '{cfg.BasePlanName}'");
    }

    private void AutoReclaimPlanCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_uiInitializing || !IsLoaded) return;
        CpuCapConfig cfg = SaveCurrentCpuSettings();
        LogPowerEvent($"AutoReclaimExternalPlan changed to {cfg.AutoReclaimExternalPlan}");
    }

    private void ManageCpuPlanCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;

        if (ManageCpuPlanCheck.IsChecked == true)
        {
            CpuCapConfig cfg = SaveCurrentCpuSettings();
            PlanEnsureResult ensure = _powerCtrl.EnsureAndActivateAorusPlan(cfg.BasePlanName, forceReclone: false);
            if (!ensure.Success)
            {
                ManageCpuPlanCheck.IsChecked = false;
                CpuPlanStatusText.Text = ensure.Message;
                CpuPlanStatusText.Foreground = new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));
                return;
            }

            _originalPowerPlanGuid = ensure.OriginalPlanGuid;
            _managedPowerPlanGuid = ensure.ManagedPlanGuid;
            _managingPowerPlan = true;
            _coordinator.ManagePowerPlan = true;
            _coordinator.OriginalPowerPlanGuid = ensure.OriginalPlanGuid.ToString();
            _coordinator.Reconciler.ManagedPlanGuid = ensure.ManagedPlanGuid;
            _coordinator.Reconciler.OriginalPlanGuid = ensure.OriginalPlanGuid;
            _powerDebouncer.Reset();
            _lastExternalWarnedGuid = Guid.Empty;
            _externalPlanWarningText = null;

            OpenPowerEventLog();
            LogPowerEvent($"ENABLED power management: {ensure.Message} | PowerEventListener={_powerEventListener?.IsRegistered} ({_powerEventListener?.RegistrationError ?? "ok"})");
            ApplyConfiguredCpuCaps("enabled", runProbe: true, bothSources: true);
        }
        else
        {
            if (_coordinator.IsGovernorArmed)
            {
                _armToggleGuard = true;
                EnableGovActionsCheck.IsChecked = false;
                _armToggleGuard = false;
                bool onAc = _powerCtrl.IsOnAcPower() ?? true;
                ReconcileResult res = _coordinator.DisarmGovernor(onAc, skipPlanReclaim: true, DateTime.UtcNow);
                RecordExecutionResult(res);
                _govLogger.WriteModeChange(armed: false);
                _planAutoEnabledByGovernor = false;
                UpdateGovernorModeVisuals(armed: false);
            }
            RestoreManagedPowerPlan();
        }
    }

    private void ApplyCpuCapsBtn_Click(object sender, RoutedEventArgs e)
    {
        _ = SaveCurrentCpuSettings();
        if (!_managingPowerPlan)
        {
            ManageCpuPlanCheck.IsChecked = true;
            return;
        }
        ApplyConfiguredCpuCaps("manual apply", runProbe: true, bothSources: true);
    }

    private void ReclonePlanBtn_Click(object sender, RoutedEventArgs e)
    {
        CpuCapConfig cfg = SaveCurrentCpuSettings();
        bool wasManaging = _managingPowerPlan;

        PlanEnsureResult ensure = _powerCtrl.EnsureAndActivateAorusPlan(
            cfg.BasePlanName,
            forceReclone: true,
            fallbackOriginalGuid: _originalPowerPlanGuid != Guid.Empty ? _originalPowerPlanGuid.ToString() : null);

        if (!ensure.Success)
        {
            CpuPlanStatusText.Text = ensure.Message;
            CpuPlanStatusText.Foreground = new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));
            LogPowerEvent($"RECLONE FAILED: {ensure.Message}");
            return;
        }

        _managedPowerPlanGuid = ensure.ManagedPlanGuid;
        if (!wasManaging)
            _originalPowerPlanGuid = ensure.OriginalPlanGuid;

        CpuFreqCapProfile effAc = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc: true, governorClampActive: false);
        CpuFreqCapProfile effDc = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc: false, governorClampActive: false);
        var (acRes, dcRes) = _powerCtrl.ApplyProfileBothSources(ensure.ManagedPlanGuid, effAc, effDc);
        IReadOnlyList<PowerSettingDiff> diffs = WindowsPowerController.DiffNonFrequencySettings(ensure.BasePlanGuid, ensure.ManagedPlanGuid, out string? diffErr);

        string diffSummary = diffErr != null
            ? $"diff error: {diffErr}"
            : $"{diffs.Count} non-freq diffs vs '{ensure.BasePlanName}'";

        if (wasManaging)
        {
            _lastExternalWarnedGuid = Guid.Empty;
            _externalPlanWarningText = null;
            bool curOnAc = _powerCtrl.IsOnAcPower() ?? true;
            _powerDebouncer.RecordApplied(curOnAc, DateTime.UtcNow);
            ReclaimPlanBtn.Visibility = Visibility.Collapsed;
            CpuPlanStatusText.Text = $"[re-cloned] {diffSummary} | {(curOnAc ? acRes.Message : dcRes.Message)}";
            CpuPlanStatusText.Foreground = new SolidColorBrush(WpfColor.FromRgb(74, 222, 128));
            LogPowerEvent($"RECLONED while active: {ensure.Message} | AC={acRes.Message} | DC={dcRes.Message} | {diffSummary}");
            StartPinnedClockProbeAsync("re-clone");
        }
        else
        {
            bool restored = WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out string restoreMsg);
            CpuPlanStatusText.Text = $"Re-cloned from '{ensure.BasePlanName}' ({diffSummary}); {restoreMsg}";
            CpuPlanStatusText.Foreground = restored && acRes.Verified && dcRes.Verified
                ? new SolidColorBrush(WpfColor.FromRgb(74, 222, 128))
                : new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));
        }
    }

    private void ReclaimPlanBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_managingPowerPlan) return;
        CpuCapConfig cfg = ReadCpuCapConfigFromUi();
        PlanEnsureResult ensure = _powerCtrl.EnsureAndActivateAorusPlan(
            cfg.BasePlanName,
            forceReclone: false,
            fallbackOriginalGuid: _originalPowerPlanGuid.ToString());
        if (ensure.Success)
        {
            _managedPowerPlanGuid = ensure.ManagedPlanGuid;
            _lastExternalWarnedGuid = Guid.Empty;
            _externalPlanWarningText = null;
            ApplyConfiguredCpuCaps("reclaimed", runProbe: true);
        }
    }

    private void ProbeClocksBtn_Click(object sender, RoutedEventArgs e) => StartPinnedClockProbeAsync("manual probe");

    private void ApplyConfiguredCpuCaps(string reason, bool runProbe = false, bool bothSources = false)
    {
        if (!_managingPowerPlan || _managedPowerPlanGuid == Guid.Empty) return;

        var sw = Stopwatch.StartNew();
        CpuCapConfig cfg = ReadCpuCapConfigFromUi();
        _coordinator.UpdateSettings(_coordinator.Settings.WithMergedLegacyCpuCapConfig(cfg), persist: false);
        _coordinator.Reconciler.ManagedPlanGuid = _managedPowerPlanGuid;
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        ReconcileResult recRes = _coordinator.ApplyProfileCpuCaps(onAc, DateTime.UtcNow, bothSources);
        sw.Stop();
        _powerDebouncer.RecordApplied(onAc, DateTime.UtcNow);
        RecordExecutionResult(recRes);

        ReclaimPlanBtn.Visibility = Visibility.Collapsed;
        _lastExternalWarnedGuid = Guid.Empty;
        _externalPlanWarningText = null; // NOTE: never clear _tugOfWarWarningText here (expires after 15s idle)
        string srcLabel = bothSources ? "AC+DC" : (onAc ? "AC" : "DC");
        string statusMsg = string.IsNullOrEmpty(recRes.CpuCapWarning)
            ? $"[{reason} {sw.ElapsedMilliseconds}ms] Synced {srcLabel} caps via reconciler"
            : recRes.CpuCapWarning;
        CpuPlanStatusText.Text = statusMsg;
        CpuPlanStatusText.Foreground = string.IsNullOrEmpty(recRes.CpuCapWarning)
            ? new SolidColorBrush(WpfColor.FromRgb(74, 222, 128))
            : new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));

        LogPowerEvent($"APPLY[{reason}] elapsed={sw.ElapsedMilliseconds}ms activeOn={(onAc ? "AC" : "Battery")} | {string.Join(" | ", recRes.AuditNotes)}");
        if (runProbe)
            StartPinnedClockProbeAsync(reason);
    }

    private void EvaluateManagedPowerPlan(string reason, PowerEventKind kind)
    {
        if (!_managingPowerPlan || _managedPowerPlanGuid == Guid.Empty) return;

        var sw = Stopwatch.StartNew();
        CpuCapConfig cfg = ReadCpuCapConfigFromUi();
        if (_powerCtrl.CheckExternalPlanChange(_managedPowerPlanGuid, out Guid extGuid, out string extName))
        {
            if (cfg.AutoReclaimExternalPlan)
            {
                DateTime nowUtc = DateTime.UtcNow;
                _recentReclaimUtc.Enqueue(nowUtc);
                while (_recentReclaimUtc.Count > 0 && (nowUtc - _recentReclaimUtc.Peek()).TotalSeconds > 15.0)
                    _recentReclaimUtc.Dequeue();

                PlanEnsureResult ensure = _powerCtrl.EnsureAndActivateAorusPlan(
                    cfg.BasePlanName,
                    forceReclone: false,
                    fallbackOriginalGuid: _originalPowerPlanGuid.ToString());
                if (ensure.Success)
                {
                    _managedPowerPlanGuid = ensure.ManagedPlanGuid;
                    _lastExternalWarnedGuid = Guid.Empty;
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
                    LogPowerEvent($"AUTO-RECLAIM[{reason}] reclaimed from '{extName}' ({extGuid}) in {sw.ElapsedMilliseconds}ms");
                    ApplyConfiguredCpuCaps($"auto-reclaimed from {extName}", runProbe: false);
                }
            }
            else
            {
                ReclaimPlanBtn.Visibility = Visibility.Visible;
                _externalPlanWarningText = $"WARNING: Active power plan changed externally to '{extName}' ({extGuid})";
                CpuPlanStatusText.Text = $"External change: '{extName}' ({extGuid})";
                CpuPlanStatusText.Foreground = new SolidColorBrush(WpfColor.FromRgb(251, 191, 36));
                if (_lastExternalWarnedGuid != extGuid)
                {
                    _lastExternalWarnedGuid = extGuid;
                    _trayManager.ShowWarning("Power Plan Changed Externally", $"Active plan switched to '{extName}'. Click Reclaim Plan or enable Auto-reclaim.");
                    LogPowerEvent($"EXTERNAL_CHANGE_WARN[{reason}] Active plan is now '{extName}' ({extGuid}) instead of AorusControl ({_managedPowerPlanGuid})");
                }
            }
            return;
        }

        if (_lastExternalWarnedGuid != Guid.Empty || !string.IsNullOrEmpty(_externalPlanWarningText))
        {
            _lastExternalWarnedGuid = Guid.Empty;
            _externalPlanWarningText = null;
            LogPowerEvent($"EXTERNAL_CHANGE_CLEARED[{reason}] Active plan is AorusControl ({_managedPowerPlanGuid}) again.");
        }

        ReclaimPlanBtn.Visibility = Visibility.Collapsed;
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        PowerEventDecision dec = _powerDebouncer.Evaluate(kind, onAc, DateTime.UtcNow);
        if (!dec.ShouldApply)
        {
            if (kind != PowerEventKind.Poll)
                LogPowerEvent($"DEBOUNCED[{reason}] {dec.Disposition} (source={(onAc ? "AC" : "Battery")})");
            return;
        }

        ReconcileResult acdcRes = _coordinator.ApplyProfileCpuCaps(onAc, DateTime.UtcNow);
        sw.Stop();
        _powerDebouncer.RecordApplied(onAc, DateTime.UtcNow);
        RecordExecutionResult(acdcRes);
        CpuPlanStatusText.Text = $"[{reason} {sw.ElapsedMilliseconds}ms] {(string.IsNullOrEmpty(acdcRes.CpuCapWarning) ? $"Synced {(onAc ? "AC" : "DC")} caps via reconciler" : acdcRes.CpuCapWarning)}";
        CpuPlanStatusText.Foreground = string.IsNullOrEmpty(acdcRes.CpuCapWarning)
            ? new SolidColorBrush(WpfColor.FromRgb(74, 222, 128))
            : new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));
        LogPowerEvent($"TRANSITION[{reason}] ({dec.Disposition}) elapsed={sw.ElapsedMilliseconds}ms source={(onAc ? "AC" : "Battery")} | {string.Join(" | ", acdcRes.AuditNotes)}");
        if (dec.ShouldProbe)
            StartPinnedClockProbeAsync(reason);
    }

    private void StartPinnedClockProbeAsync(string reason)
    {
        Dispatcher.InvokeAsync(() => CpuClockProbeText.Text = $"Clock Probe: running ({reason})...");
        _ = Task.Run(async () =>
        {
            await _clockProbeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                CoreClockSampleReport pRep = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.PcoreAffinityMask, 1200);
                CoreClockSampleReport eRep = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.EcoreAffinityMask, 1200);
                bool? onAc = _powerCtrl.IsOnAcPower();
                string src = onAc.HasValue ? (onAc.Value ? "AC" : "Battery") : "?";
                string msg = $"Probe[{reason} | {src}] P-pin(0xFFFF) P-peak={pRep.PcorePeakMHz} avg={pRep.PcoreAvgActiveMHz} MHz | E-pin(0xFF0000) E-peak={eRep.EcorePeakMHz} avg={eRep.EcoreAvgActiveMHz} MHz";
                LogPowerEvent(msg);
                await Dispatcher.InvokeAsync(() =>
                {
                    CpuClockProbeText.Text = $"Clocks ({src}): P={pRep.PcorePeakMHz} / E={eRep.EcorePeakMHz} MHz ({reason})";
                });
            }
            catch (Exception ex)
            {
                LogPowerEvent($"Clock probe error ({reason}): {ex.Message}");
                await Dispatcher.InvokeAsync(() => CpuClockProbeText.Text = $"Clock Probe error: {ex.Message}");
            }
            finally
            {
                _clockProbeLock.Release();
            }
        });
    }

    private void RestoreManagedPowerPlan()
    {
        if (!_managingPowerPlan) return;
        _managingPowerPlan = false;
        _coordinator.ManagePowerPlan = false;
        _powerDebouncer.Reset();
        _lastExternalWarnedGuid = Guid.Empty;
        _externalPlanWarningText = null;
        _tugOfWarWarningText = null;
        _tugOfWarNotified = false;
        ReclaimPlanBtn.Visibility = Visibility.Collapsed;

        string restoreLogMsg = "No original plan GUID recorded";
        if (_originalPowerPlanGuid != Guid.Empty)
        {
            bool ok = WindowsPowerController.RestorePlan(_originalPowerPlanGuid, out string msg);
            restoreLogMsg = msg;
            CpuPlanStatusText.Text = msg;
            CpuPlanStatusText.Foreground = ok
                ? new SolidColorBrush(WpfColor.FromRgb(148, 163, 184))
                : new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));
        }
        else
        {
            CpuPlanStatusText.Text = "Idle (plan unmanaged)";
            CpuPlanStatusText.Foreground = new SolidColorBrush(WpfColor.FromRgb(148, 163, 184));
        }

        LogPowerEvent($"DISABLED power management: {restoreLogMsg}");
        RestorePausedAutoPowerPlanIfNeeded("restore managed plan");
        if (!_coordinator.IsGovernorArmed && !_coordinator.Reconciler.HasAnyOwnedOverride)
            _coordinator.Watchdog.StopCleanly();
        ClosePowerEventLog();
    }

    private void RestorePausedAutoPowerPlanIfNeeded(string context)
    {
        if (string.IsNullOrWhiteSpace(_pausedAutoPowerPlanPath))
            return;

        string path = _pausedAutoPowerPlanPath;
        _pausedAutoPowerPlanPath = null;
        _coordinator.PausedAutoPowerPlanPath = null;
        if (_coordinator.Watchdog.IsRunning)
            _coordinator.Watchdog.UpdateOwnership(_coordinator.Reconciler.BuildOwnershipSnapshot());

        bool ok = CompanionProcessDetector.TryRelaunchAutoPowerPlan(path, out string msg);
        _govLogger.WriteExecutionNote($"AutoPowerPlan restore ({context}): {msg}");
        LogPowerEvent($"RESTORE_AUTOPOWERPLAN[{context}] Success={ok}: {msg}");
    }

    private void UpdateGovernorModeVisuals(bool armed)
    {
        bool watchdogAlive = _coordinator.Watchdog.IsRunning;
        ManageCpuPlanCheck.IsEnabled = !armed;
        ReclonePlanBtn.IsEnabled = !armed;
        if (armed)
        {
            GovModeBadge.Background = new SolidColorBrush(WpfColor.FromRgb(18, 54, 36));
            GovModeBadge.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(34, 197, 94));
            GovModeBadgeText.Foreground = new SolidColorBrush(WpfColor.FromRgb(74, 222, 128));
            GovModeBadgeText.Text = watchdogAlive ? "ACTIONS ARMED (WATCHDOG LIVE)" : "ACTIONS ARMED (NO WATCHDOG)";
        }
        else
        {
            GovModeBadge.Background = new SolidColorBrush(WpfColor.FromRgb(43, 33, 18));
            GovModeBadge.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(245, 158, 11));
            GovModeBadgeText.Foreground = new SolidColorBrush(WpfColor.FromRgb(251, 191, 36));
            GovModeBadgeText.Text = "LOG-ONLY (NO WRITES)";
        }
    }

    private void EnableGovActionsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _armToggleGuard) return;

        if (EnableGovActionsCheck.IsChecked == true)
        {
            if (!Program.IsAdministrator())
            {
                _armToggleGuard = true;
                EnableGovActionsCheck.IsChecked = false;
                _armToggleGuard = false;
                _govAlertWarningText = "Run AorusControl as Administrator to enable Governor Actions.";
                return;
            }

            if (_pollTimer.Interval.TotalMilliseconds > 2000)
            {
                IntervalCombo.SelectedIndex = 0; // 1s
                _pollTimer.Interval = TimeSpan.FromMilliseconds(1000);
                _govLogger.WriteExecutionNote("Poll interval reset from >2s to 1s on Governor Arm.");
            }

            CompanionAppsStatus apps = _companionDetector.GetSnapshot(DateTime.UtcNow);
            string autoPowerPlanNote = "AutoPowerPlan not running";
            if (CompanionProcessDetector.StopAutoPowerPlan(out string? pausedPath, out string stopMsg))
            {
                _pausedAutoPowerPlanPath = pausedPath;
                autoPowerPlanNote = "AutoPowerPlan paused (restores on exit)";
                _govLogger.WriteExecutionNote(stopMsg);
                LogPowerEvent($"ARM_AUTOPOWERPLAN: {stopMsg}");
            }
            else if (apps.AutoPowerPlanRunning)
            {
                autoPowerPlanNote = $"AutoPowerPlan stop failed ({stopMsg})";
                _govLogger.WriteExecutionNote($"WARNING: {stopMsg}");
                LogPowerEvent($"ARM_AUTOPOWERPLAN_WARN: {stopMsg}");
            }

            _preArmAutoReclaimState = AutoReclaimPlanCheck.IsChecked == true;
            if (!_preArmAutoReclaimState)
            {
                AutoReclaimPlanCheck.IsChecked = true;
                _govLogger.WriteExecutionNote("Enabled Auto-reclaim on AorusControl plan for Governor Actions.");
                LogPowerEvent("ARM_AUTOPOWERPLAN: Auto-reclaim enabled.");
            }

            bool wasManagingPlan = _managingPowerPlan;
            if (!_managingPowerPlan)
            {
                ManageCpuPlanCheck.IsChecked = true;
                if (!_managingPowerPlan || _managedPowerPlanGuid == Guid.Empty)
                {
                    AutoReclaimPlanCheck.IsChecked = _preArmAutoReclaimState;
                    RestorePausedAutoPowerPlanIfNeeded("arm plan failure");
                    _armToggleGuard = true;
                    EnableGovActionsCheck.IsChecked = false;
                    _armToggleGuard = false;
                    _govAlertWarningText = "Cannot arm Governor Actions: failed to activate managed AorusControl power plan.";
                    return;
                }
            }

            _coordinator.PausedAutoPowerPlanPath = _pausedAutoPowerPlanPath;
            _planAutoEnabledByGovernor = !wasManagingPlan;
            _govAlertWarningText = null;
            _govAlertMuted = false;
            _recentReclaimUtc.Clear();
            _tugOfWarWarningText = null;
            _tugOfWarNotified = false;
            _simulateHangStopHeartbeat = false;
            Interlocked.Exchange(ref _lastPollCompletedUtcTicks, DateTime.UtcNow.Ticks);
            Interlocked.Exchange(ref _heartbeatStallLogged, 0);

            EcTelemetry ecNow = _wmiReader.ReadSnapshot();
            if (!_coordinator.ArmGovernor(_managedPowerPlanGuid, _originalPowerPlanGuid, ecNow, DateTime.UtcNow, out string? armErr))
            {
                AutoReclaimPlanCheck.IsChecked = _preArmAutoReclaimState;
                if (!wasManagingPlan)
                    ManageCpuPlanCheck.IsChecked = false;
                RestorePausedAutoPowerPlanIfNeeded("arm watchdog failure");
                _armToggleGuard = true;
                EnableGovActionsCheck.IsChecked = false;
                _armToggleGuard = false;
                _govAlertWarningText = $"Cannot arm Governor Actions: {armErr ?? "aorus-watchdog.exe could not be started."}";
                return;
            }

            ApplyGuardInputs(writeBackToUi: true);
            if (wasManagingPlan)
                ApplyConfiguredCpuCaps("armed", runProbe: false, bothSources: true);
            _govLogger.WriteModeChange(armed: true);
            UpdateGovernorModeVisuals(armed: true);
            string armSummary = $"Watchdog PID={_coordinator.Watchdog.ProcessId} live | {autoPowerPlanNote} | Auto-reclaim ON";
            _govLogger.WriteExecutionNote($"Governor Actions ARMED ({armSummary}, ManagedPlan={_managedPowerPlanGuid}, GCC={(apps.GccRunning ? "Running" : "Closed")})");
            LogPowerEvent($"GOVERNOR ARMED: {armSummary}");
            _trayManager.ShowInfo("Governor Actions Armed", armSummary);
        }
        else
        {
            bool onAc = _powerCtrl.IsOnAcPower() ?? true;
            ReconcileResult res = _coordinator.DisarmGovernor(onAc, skipPlanReclaim: _planAutoEnabledByGovernor, DateTime.UtcNow);
            RecordExecutionResult(res);
            _govAlertWarningText = null;
            _govAlertMuted = false;
            _govLogger.WriteModeChange(armed: false);
            _govLogger.WriteExecutionNote("Governor Actions DISARMED (returned to Log-Only).");

            if (!_preArmAutoReclaimState && AutoReclaimPlanCheck.IsChecked == true)
                AutoReclaimPlanCheck.IsChecked = false;

            if (_planAutoEnabledByGovernor)
            {
                _planAutoEnabledByGovernor = false;
                ManageCpuPlanCheck.IsChecked = false;
            }
            UpdateGovernorModeVisuals(armed: false);
            GovOverridesText.Text = $"Overrides: {_coordinator.ActiveOverridesSummary}";
        }
    }

    private void HandleUnexpectedWatchdogExit(ReconcileResult res)
    {
        RecordExecutionResult(res);
        _govLogger.WriteModeChange(armed: false);
        _armToggleGuard = true;
        EnableGovActionsCheck.IsChecked = false;
        _armToggleGuard = false;
        _govAlertWarningText = res.NotificationMessage;
        _govAlertMuted = false;

        _planAutoEnabledByGovernor = false;
        RestoreManagedPowerPlan();
        if (ManageCpuPlanCheck.IsChecked == true)
            ManageCpuPlanCheck.IsChecked = false;
        UpdateGovernorModeVisuals(armed: false);
    }

    private void RecordExecutionResult(ReconcileResult res)
    {
        foreach (string note in res.AuditNotes)
        {
            _govLogger.WriteExecutionNote(note);
            LogPowerEvent($"[REC] {note}");
        }

        if (!string.IsNullOrEmpty(res.CpuCapWarning))
            _govAlertWarningText = res.CpuCapWarning;
        else if (!string.IsNullOrEmpty(res.GpuLockWarning))
            _govAlertWarningText = res.GpuLockWarning;
        else if (!string.IsNullOrEmpty(res.DynamicBoostWarning))
            _govAlertWarningText = res.DynamicBoostWarning;
        else if (!string.IsNullOrEmpty(res.ExternalFanWarning))
            _govAlertWarningText = res.ExternalFanWarning;
        else if (res.ActionsAttempted && !res.IsCriticalAlert)
            _govAlertWarningText = null;

        if (res.NotificationRequired)
        {
            if (res.IsCriticalAlert)
            {
                _trayManager.ShowError(res.NotificationTitle, res.NotificationMessage);
                SystemSounds.Exclamation.Play();
            }
            else if (!string.IsNullOrEmpty(res.ExternalFanWarning))
            {
                _trayManager.ShowWarning(res.NotificationTitle, res.NotificationMessage);
                SystemSounds.Exclamation.Play();
            }
            else
            {
                _trayManager.ShowInfo(res.NotificationTitle, res.NotificationMessage);
                SystemSounds.Asterisk.Play();
            }
        }
    }

    private void ShowSimBarCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        SimInputBar.Visibility = ShowSimBarCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (ShowSimBarCheck.IsChecked != true)
            ClearSimulation();
    }

    private void SetSimTemps(int cpu, int gpu, string label)
    {
        SimCpuBox.Text = cpu.ToString();
        SimGpuBox.Text = gpu.ToString();
        _simTickCount = 0;
        _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = cpu, GpuTempC = gpu };
        SimStatusText.Text = $"Sim: {label} ({cpu}/{gpu}C)";
        _govLogger.WriteExecutionNote($"SIM_INJECT: {label} CPU={cpu}C GPU={gpu}C");
        PollOnce();
    }

    private void ClearSimulation()
    {
        _simTickCount = 0;
        _simOverride = new SimulatedSensorOverride { Enabled = false };
        SimStatusText.Text = "Sim: Off";
        _govLogger.WriteExecutionNote("SIM_CLEAR: Live hardware sensors restored.");
        PollOnce();
    }

    private void SimPresetNormalBtn_Click(object sender, RoutedEventArgs e) => SetSimTemps(65, 58, "Normal");
    private void SimPresetWarnBtn_Click(object sender, RoutedEventArgs e) => SetSimTemps(89, 74, "Warn");
    private void SimPresetClampBtn_Click(object sender, RoutedEventArgs e) => SetSimTemps(96, 86, "Clamp");
    private void SimPresetCoolBtn_Click(object sender, RoutedEventArgs e) => SetSimTemps(68, 60, "Cool");

    private void SimPresetFaultMissingBtn_Click(object sender, RoutedEventArgs e)
    {
        _simTickCount = 0;
        _simOverride = new SimulatedSensorOverride { Enabled = true, SimulateMissingCpu = true };
        SimStatusText.Text = "Sim: Missing CPU Fault (5s)";
        _govLogger.WriteExecutionNote("SIM_INJECT: Missing CPU read (fault in 5s)");
        PollOnce();
    }

    private void SimPresetFaultFreezeBtn_Click(object sender, RoutedEventArgs e)
    {
        _simTickCount = 0;
        _simOverride = new SimulatedSensorOverride { Enabled = true, CpuTempC = 76, GpuTempC = 76, SimulateFreeze = true };
        SimStatusText.Text = "Sim: Multi-Sensor Freeze (30s)";
        _govLogger.WriteExecutionNote("SIM_INJECT: Multi-sensor freeze at 76/76C (fault in 30s)");
        PollOnce();
    }

    private void SimInjectCustomBtn_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(SimCpuBox.Text, out int c) && int.TryParse(SimGpuBox.Text, out int g))
            SetSimTemps(Math.Clamp(c, 25, 110), Math.Clamp(g, 25, 105), "Custom");
    }

    private void SimClearBtn_Click(object sender, RoutedEventArgs e) => ClearSimulation();

    private void TouchPowerWatchdogHeartbeat()
    {
        if ((_testHarnessEnabled && _simulateHangStopHeartbeat) || _explicitExit)
            return;
        if (!_coordinator.Watchdog.IsRunning)
            return;

        DateTime nowUtc = DateTime.UtcNow;
        if (!_coordinator.Watchdog.TryPulseHeartbeat(nowUtc))
        {
            if (Interlocked.Exchange(ref _heartbeatStallLogged, 1) == 0)
            {
                long lastPollTicks = Interlocked.Read(ref _lastPollCompletedUtcTicks);
                double ageSec = (nowUtc - new DateTime(lastPollTicks, DateTimeKind.Utc)).TotalSeconds;
                string msg = $"[WATCHDOG_HEARTBEAT_HALTED] UI/coordinator loop stalled for {ageSec:F1}s (>{MaxPollStallBeforeStopHeartbeatSec:F0}s); stopping heartbeat so watchdog fires.";
                _govLogger.WriteExecutionNote(msg);
                LogPowerEvent(msg);
            }
        }
        else
        {
            Interlocked.Exchange(ref _heartbeatStallLogged, 0);
        }
    }

    private static string? ResolveWatchdogExePath()
    {
        string sibling = System.IO.Path.Combine(AppContext.BaseDirectory, "aorus-watchdog.exe");
        if (File.Exists(sibling)) return sibling;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int depth = 0; depth < 6 && dir != null; depth++, dir = dir.Parent)
        {
            string candidate = System.IO.Path.Combine(dir.FullName, "src", "AorusControl.Watchdog", "bin",
#if DEBUG
                "Debug",
#else
                "Release",
#endif
                "net8.0-windows", "aorus-watchdog.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    private void OpenPowerEventLog()
    {
        ClosePowerEventLog();
        lock (_powerLogLock)
        {
            _powerEventLogPath = System.IO.Path.Combine(GetLogsDirectory(), $"app-power-events-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            var fs = new FileStream(_powerEventLogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            _powerEventLogWriter = new StreamWriter(fs, new UTF8Encoding(false)) { AutoFlush = true };
        }
    }

    private void LogPowerEvent(string message)
    {
        lock (_powerLogLock)
        {
            if (_powerEventLogWriter == null) return;
            _powerEventLogWriter.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}");
        }
    }

    private void ClosePowerEventLog()
    {
        lock (_powerLogLock)
        {
            _powerEventLogWriter?.Dispose();
            _powerEventLogWriter = null;
        }
    }

    private void ChargeLimitSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ChargeSliderText != null)
            ChargeSliderText.Text = $"{(int)Math.Round(ChargeLimitSlider.Value)}%";
    }

    private void HealthChargeBtn_Click(object sender, RoutedEventArgs e)
    {
        ChargeLimitSlider.Value = 60;
        ApplyChargeLimit(60, fullCapacity: false);
    }

    private void BalancedChargeBtn_Click(object sender, RoutedEventArgs e)
    {
        ChargeLimitSlider.Value = 80;
        ApplyChargeLimit(80, fullCapacity: false);
    }

    private void FullChargeBtn_Click(object sender, RoutedEventArgs e) => ApplyChargeLimit(null, fullCapacity: true);

    private void ApplyChargeLimitBtn_Click(object sender, RoutedEventArgs e)
    {
        int pct = (int)Math.Round(ChargeLimitSlider.Value);
        ApplyChargeLimit(pct, fullCapacity: false);
    }

    private void ApplyChargeLimit(int? stopPercent, bool fullCapacity)
    {
        ChargeWriteResult result = fullCapacity
            ? _wmiWriter.SetFullCapacity(_wmiReader)
            : _wmiWriter.SetChargeLimit(stopPercent!.Value, _wmiReader);

        ChargeWriteStatusText.Text = result.Message;
        ChargeWriteStatusText.Foreground = (result.Success && result.Verified)
            ? new SolidColorBrush(WpfColor.FromRgb(74, 222, 128))
            : new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));

        PollOnce();
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_explicitExit)
        {
            e.Cancel = true;
            Hide();
            if (!_shownMinimizeHint)
            {
                _shownMinimizeHint = true;
                _trayManager.ShowMinimizedNotice();
            }
            return;
        }

        _pollTimer.Stop();
        _testControlTimer?.Stop();
        _watchdogHeartbeatTimer?.Dispose();
        _watchdogHeartbeatTimer = null;
        ReconcileResult exitRes = _coordinator.ShutdownClean(_powerCtrl.IsOnAcPower() ?? true);
        RecordExecutionResult(exitRes);
        RestoreManagedPowerPlan();
        RestorePausedAutoPowerPlanIfNeeded("app exit");
        _coordinator.Dispose();
        string markerPath = GpuClockController.GetDefaultMarkerPath(AppContext.BaseDirectory);
        if (File.Exists(markerPath))
        {
            _ = GpuClockController.ResetGpuClocks(markerPath);
        }
        ClosePowerEventLog();
        _powerEventListener?.Dispose();
        _powerEventListener = null;
        if (_hotkeyRegistered && _hwndSource != null)
        {
            _ = UnregisterHotKey(_hwndSource.Handle, HotkeyIdMarkEvent);
            _hotkeyRegistered = false;
        }
        if (_powerNotifyHandle != IntPtr.Zero)
        {
            UnregisterPowerSettingNotification(_powerNotifyHandle);
            _powerNotifyHandle = IntPtr.Zero;
        }
        _hwndSource?.RemoveHook(WndProc);
        _govLogger.Dispose();
        _csvLogger.Dispose();
        _clockReader.Dispose();
        _hwinfoReader.Dispose();
        _wmiWriter.Dispose();
        _wmiReader.Dispose();
        _nvmlReader.Dispose();
        _trayManager.Dispose();
        base.OnClosing(e);
    }

    private void ExitApplication()
    {
        _explicitExit = true;
        Close();
        System.Windows.Application.Current.Shutdown();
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
            lines = new List<string>();
            while (sr.ReadLine() is { } line)
                lines.Add(line);
        }
        catch
        {
            return;
        }

        if (lines.Count < _testControlLineCursor)
            _testControlLineCursor = 0;

        while (_testControlLineCursor < lines.Count)
        {
            string cmd = lines[_testControlLineCursor++].Trim();
            if (string.IsNullOrWhiteSpace(cmd) || cmd.StartsWith('#'))
                continue;

            switch (cmd.ToLowerInvariant())
            {
                case "start-gov-log":
                    if (!_govLogger.IsLogging) ToggleGovLogBtn_Click(this, new RoutedEventArgs());
                    break;
                case "stop-gov-log":
                    if (_govLogger.IsLogging) ToggleGovLogBtn_Click(this, new RoutedEventArgs());
                    break;
                case "sim-show":
                    ShowSimBarCheck.IsChecked = true;
                    break;
                case "sim-hide":
                    ShowSimBarCheck.IsChecked = false;
                    break;
                case "arm":
                    EnableGovActionsCheck.IsChecked = true;
                    break;
                case "disarm":
                    EnableGovActionsCheck.IsChecked = false;
                    break;
                case "normal":
                    SimPresetNormalBtn_Click(this, new RoutedEventArgs());
                    break;
                case "warn":
                    SimPresetWarnBtn_Click(this, new RoutedEventArgs());
                    break;
                case "clamp":
                    SimPresetClampBtn_Click(this, new RoutedEventArgs());
                    break;
                case "clamp-hard":
                    SetSimTemps(99, 89, "ClampHard");
                    break;
                case string p when p.StartsWith("profile ", StringComparison.Ordinal):
                    string pArg = p["profile ".Length..].Trim();
                    if (Enum.TryParse<PowerProfileId>(pArg, ignoreCase: true, out PowerProfileId pid))
                    {
                        _coordinator.UpdateSettings(_coordinator.Settings with { SelectedPowerProfile = pid }, persist: false);
                        PollOnce();
                    }
                    break;
                case string fm when fm.StartsWith("fan ", StringComparison.Ordinal):
                    string[] fParts = fm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (fParts.Length >= 2 && Enum.TryParse<FanProfileMode>(fParts[1], ignoreCase: true, out FanProfileMode fmode))
                    {
                        int duty = fParts.Length >= 3 && int.TryParse(fParts[2], out int dVal)
                            ? Math.Clamp(dVal, AppSettingsV2.MinFixedFanDuty, AppSettingsV2.MaxFixedFanDuty)
                            : _coordinator.Settings.FixedFanDuty;
                        _coordinator.UpdateSettings(_coordinator.Settings with { SelectedFanProfile = fmode, FixedFanDuty = duty }, persist: false);
                        PollOnce();
                    }
                    break;
                case "dynboost-off":
                    _coordinator.UpdateSettings(_coordinator.Settings with { PerformanceDisableDynamicBoost = true }, persist: false);
                    PollOnce();
                    break;
                case "dynboost-on":
                    _coordinator.UpdateSettings(_coordinator.Settings with { PerformanceDisableDynamicBoost = false }, persist: false);
                    PollOnce();
                    break;
                case "ladder-on":
                    _coordinator.UpdateSettings(_coordinator.Settings with { FanReleaseLadder = _coordinator.Settings.FanReleaseLadder with { Enabled = true } }, persist: false);
                    break;
                case "ladder-off":
                    _coordinator.UpdateSettings(_coordinator.Settings with { FanReleaseLadder = _coordinator.Settings.FanReleaseLadder with { Enabled = false } }, persist: false);
                    break;
                case "cool":
                    SimPresetCoolBtn_Click(this, new RoutedEventArgs());
                    break;
                case "missing":
                    SimPresetFaultMissingBtn_Click(this, new RoutedEventArgs());
                    break;
                case "freeze":
                    SimPresetFaultFreezeBtn_Click(this, new RoutedEventArgs());
                    break;
                case "clear-sim":
                    SimClearBtn_Click(this, new RoutedEventArgs());
                    break;
                case "ack-fault":
                    AckFaultBtn_Click(this, new RoutedEventArgs());
                    break;
                case "manage-plan-on":
                    ManageCpuPlanCheck.IsChecked = true;
                    break;
                case "manage-plan-off":
                    ManageCpuPlanCheck.IsChecked = false;
                    break;
                case "hang":
                    _simulateHangStopHeartbeat = true;
                    break;
                case string s when s == "hang-ui" || s.StartsWith("hang-ui ", StringComparison.Ordinal):
                    int hangSec = 40;
                    string[] hParts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (hParts.Length >= 2 && int.TryParse(hParts[1], out int parsedSec))
                        hangSec = Math.Clamp(parsedSec, 1, 120);
                    string hangMsg = $"[TEST_CONTROL] Blocking UI thread for {hangSec}s at {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}";
                    LogPowerEvent(hangMsg);
                    _govLogger.WriteExecutionNote(hangMsg);
                    Thread.Sleep(hangSec * 1000);
                    LogPowerEvent($"[TEST_CONTROL] UI thread unblocked at {DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}");
                    break;
                case "unhang":
                    _simulateHangStopHeartbeat = false;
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
                    LogPowerEvent("[TEST_CONTROL] Executed 'exit'");
                    ExitApplication();
                    return;
                default:
                    LogPowerEvent($"[TEST_CONTROL] Ignored unknown command '{cmd}'");
                    continue;
            }

            LogPowerEvent($"[TEST_CONTROL] Executed '{cmd}'");
        }
    }

    private void WriteTestControlStatus(TelemetrySnapshot s)
    {
        if (!_testHarnessEnabled || string.IsNullOrEmpty(_testStatusPath))
            return;

        try
        {
            bool wdAlive = _coordinator.Watchdog.IsRunning;
            int? wdPid = _coordinator.Watchdog.ProcessId;

            string content = string.Join(Environment.NewLine,
                $"TimestampLocal={s.TimestampLocal:yyyy-MM-dd HH:mm:ss.fff}",
                $"Pid={Environment.ProcessId}",
                $"IsAdmin={Program.IsAdministrator()}",
                $"Armed={_coordinator.IsGovernorArmed}",
                $"WatchdogPid={wdPid?.ToString() ?? ""}",
                $"WatchdogAlive={wdAlive}",
                $"LastPollAgeSec={(DateTime.UtcNow - new DateTime(Interlocked.Read(ref _lastPollCompletedUtcTicks), DateTimeKind.Utc)).TotalSeconds:F2}",
                $"WatchdogStatePath={_coordinator.Watchdog.StatePath}",
                $"FanOverrideOwned={_coordinator.Reconciler.FixedFanOverrideOwned}",
                $"PreservedExternalTurbo={_coordinator.Reconciler.PreservedExternalTurbo}",
                $"GpuLockApplied={_coordinator.Reconciler.GpuLockApplied}",
                $"HasAnyOwnedOverride={_coordinator.Reconciler.HasAnyOwnedOverride}",
                $"Profile={_coordinator.Settings.SelectedPowerProfile}",
                $"FanMode={_coordinator.Settings.SelectedFanProfile}",
                $"LadderRung={_coordinator.FanLadder.CurrentRung}",
                $"LadderDuty={_coordinator.FanLadder.ActiveFixedDuty?.ToString() ?? ""}",
                $"AntiOscHold={_coordinator.FanLadder.AntiOscillationHoldActive}",
                $"ClampTier={_coordinator.Governor.ClampTier}",
                $"DynamicBoostOff={_coordinator.Reconciler.DynamicBoostOverrideOwned}",
                $"AutoPowerPlanRunning={s.CompanionApps?.AutoPowerPlanRunning ?? false}",
                $"GovState={s.Governor?.StateDisplayName ?? ""}",
                $"GovReason={s.Governor?.Reason ?? ""}",
                $"Overrides={_coordinator.ActiveOverridesSummary}",
                $"Plan={s.Power.ActivePlanName ?? ""}",
                $"OnAc={s.Power.OnAcPower?.ToString() ?? ""}",
                $"CpuCaps=P:{s.Power.PcoreMaxFreqMHz?.ToString() ?? "--"}/E:{s.Power.EcoreMaxFreqMHz?.ToString() ?? "--"}",
                $"Fans={s.Ec.Fan1Rpm?.ToString() ?? "--"}/{s.Ec.Fan2Rpm?.ToString() ?? "--"}RPM Duty={s.Ec.CpuFanDutyRaw?.ToString() ?? "--"}/{s.Ec.GpuFanDutyRaw?.ToString() ?? "--"}",
                $"FixedFan={s.Ec.FixedFanStatus?.ToString() ?? "--"}/{s.Ec.FixedFanSpeed?.ToString() ?? "--"}",
                $"GpuClk={s.Gpu.GraphicsClockMHz?.ToString() ?? "--"}MHz P{s.Gpu.PState?.ToString() ?? "--"}",
                $"GovLogPath={_govLogger.FilePath ?? ""}",
                $"SimStatus={SimStatusText.Text}",
                $"Alert={_govAlertWarningText ?? ""}",
                $"TugOfWarAlert={_tugOfWarWarningText ?? ""}") + Environment.NewLine;

            using var fs = new FileStream(_testStatusPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            using var sw = new StreamWriter(fs, new UTF8Encoding(false));
            sw.Write(content);
        }
        catch
        {
            // Best-effort status snapshot
        }
    }

    private void TriggerTestHarnessPause(string pausePoint, string target)
    {
        if (!_testHarnessEnabled || string.IsNullOrEmpty(_testPausedPath))
            return;

        if (!string.Equals(Volatile.Read(ref _armedTestPausePoint), pausePoint, StringComparison.Ordinal))
            return;

        // One-shot consume so a later step does not re-pause unexpectedly.
        if (Interlocked.CompareExchange(ref _armedTestPausePoint, null, pausePoint) != pausePoint)
            return;

        bool wdAlive = _coordinator.Watchdog.IsRunning;
        int? wdPid = _coordinator.Watchdog.ProcessId;
        string wdStatePath = _coordinator.Watchdog.StatePath;
        string msg = $"[TEST_PAUSE] Point={pausePoint} Target={target} Pid={Environment.ProcessId} WatchdogAlive={wdAlive} WatchdogPid={wdPid?.ToString() ?? ""} State={wdStatePath}";
        LogPowerEvent(msg);
        _govLogger.WriteExecutionNote(msg);

        try
        {
            string tmpPath = _testPausedPath + ".tmp";
            string payload = string.Join(Environment.NewLine,
                $"PausePoint={pausePoint}",
                $"Target={target}",
                $"Pid={Environment.ProcessId}",
                $"WatchdogAlive={wdAlive}",
                $"WatchdogPid={wdPid?.ToString() ?? ""}",
                $"WatchdogStatePath={wdStatePath}",
                $"TimestampLocal={DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}") + Environment.NewLine;
            File.WriteAllText(tmpPath, payload, new UTF8Encoding(false));
            File.Move(tmpPath, _testPausedPath, overwrite: true);
        }
        catch (Exception ex)
        {
            LogPowerEvent($"[TEST_PAUSE_ERR] {ex.Message}");
        }

        // Hold this thread inside the critical window awaiting deterministic hard-kill by the harness.
        Thread.Sleep(60_000);
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { if (File.Exists(path)) File.Delete(path); } catch { /* ignore */ }
    }
}
