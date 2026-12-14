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

    private readonly GigabyteWmiReader _wmiReader = new();
    private readonly GigabyteWmiWriter _wmiWriter = new();
    private readonly NvmlReader _nvmlReader = new();
    private readonly WindowsPowerReader _powerReader = new();
    private readonly PassiveCoreClockReader _clockReader = new();
    private readonly HwinfoSharedMemoryReader _hwinfoReader = new();
    private readonly CompanionProcessDetector _companionDetector = new();
    private readonly WindowsPowerController _powerCtrl = new();
    private readonly ThermalGuard _thermalGuard = new();
    private readonly TemperatureGovernor _governor = new();
    private readonly CsvTelemetryLogger _csvLogger = new();
    private readonly GovernorDecisionLogger _govLogger = new();
    private readonly TrayManager _trayManager = new();
    private readonly DispatcherTimer _pollTimer = new();
    private readonly List<TelemetrySnapshot> _history = new(MaxTrendSamples);
    private readonly SemaphoreSlim _clockProbeLock = new(1, 1);
    private readonly PowerEventDebouncer _powerDebouncer = new();
    private readonly object _powerLogLock = new();

    private bool _alarmMuted;
    private bool _explicitExit;
    private bool _shownMinimizeHint;
    private bool _curveLoaded;
    private bool _chargeSliderSynced;
    private bool _managingPowerPlan;
    private bool _gpuClocksLocked;
    private int? _originalGpuPowerLimitWatts;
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
    private Process? _powerWatchdogProc;
    private WatchdogState? _powerWatchdogState;
    private string? _powerWatchdogStatePath;
    private string? _powerWatchdogHbPath;
    private StreamWriter? _powerEventLogWriter;
    private string? _powerEventLogPath;
    private DateTime _lastAlarmBeepUtc = DateTime.MinValue;
    private string? _pendingEventMark;
    private int _eventMarkCount;
    private long? _pendingCrashKp41RecordId;

    public MainWindow()
    {
        InitializeComponent();

        bool isAdmin = Program.IsAdministrator();
        UpdateAdminBadge(isAdmin);

        _trayManager.OpenRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _trayManager.ToggleLoggingRequested += () => Dispatcher.Invoke(ToggleCsvLogging);
        _trayManager.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        _pollTimer.Interval = TimeSpan.FromMilliseconds(1000);
        _pollTimer.Tick += (_, _) => PollOnce();
        _pollTimer.Start();

        Loaded += (_, _) =>
        {
            InitializeCpuCapSettingsUi();
            CheckStaleGpuLockOnStartup();
            CheckUncleanShutdownOnStartup();
            RegisterPowerNotifications();
            PollOnce();
            RefreshFanCurve();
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
                Dispatcher.BeginInvoke(() => EvaluateManagedPowerPlan($"PowerListener_Resume:{src}", PowerEventKind.WakeResume));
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
                Dispatcher.BeginInvoke(() => EvaluateManagedPowerPlan($"WM_POWERBROADCAST(0x{ev:X})", PowerEventKind.WakeResume));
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
        }
        else
        {
            AdminBadgeText.Text = "NON-ADMIN";
            RelaunchAdminBtn.Visibility = Visibility.Visible;
            ChargeControlPanel.IsEnabled = false;
            ChargeWriteStatusText.Text = "Run as Admin to write battery charge settings";
            ChargeWriteStatusText.Foreground = new SolidColorBrush(WpfColor.FromRgb(251, 191, 36));
        }
    }

    private void PollOnce()
    {
        ApplyGuardInputs();

        DateTime nowUtc = DateTime.UtcNow;
        double gapSeconds = (nowUtc - _lastPollUtc).TotalSeconds;
        _lastPollUtc = nowUtc;
        if (_managingPowerPlan)
        {
            TouchPowerWatchdogHeartbeat();
            PowerEventKind pollKind = gapSeconds >= 5.0 ? PowerEventKind.WakeResume : PowerEventKind.Poll;
            string pollReason = gapSeconds >= 5.0 ? $"WallClockGap_Resume({gapSeconds:F1}s)" : "poll";
            EvaluateManagedPowerPlan(pollReason, pollKind);
        }

        EcTelemetry ec = _wmiReader.ReadSnapshot();
        GpuTelemetry gpu = PollNvmlCheck.IsChecked == true
            ? _nvmlReader.ReadSnapshot()
            : new GpuTelemetry { IsAvailable = false, Error = "NVML polling paused" };
        PowerPlanTelemetry power = _powerReader.ReadSnapshot();
        CpuClockTelemetry cpuClocks = _clockReader.ReadSnapshot();
        HwinfoTelemetry hwinfo = _hwinfoReader.ReadSnapshot();

        var (state, msg) = _thermalGuard.Evaluate(ec, gpu);
        GovernorEvaluation govEval = _governor.Evaluate(nowUtc, ec, gpu, power.OnAcPower, hwinfo);
        _govLogger.WriteIfRelevant(govEval, ec, gpu);
        CompanionAppsStatus companionApps = _companionDetector.GetSnapshot(nowUtc);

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
            string drainWarn = s.Power.IsDrainingOnAc ? " [DRAIN ON AC!]" : "";
            BatteryRateText.Text = $"Rate: {s.Power.BatteryRateWatts:+0.0;-0.0;0.0} W{drainWarn}";
            BatteryRateText.Foreground = s.Power.IsDrainingOnAc
                ? new SolidColorBrush(WpfColor.FromRgb(248, 113, 113))
                : new SolidColorBrush(WpfColor.FromRgb(184, 196, 217));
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

        // Alert banner (combines ThermalGuard and Governor alerts)
        if (s.GuardState == GuardState.Cutoff || s.Governor?.State is GovernorState.Clamp or GovernorState.SensorFault)
        {
            AlertBanner.Visibility = Visibility.Visible;
            AlertBanner.Background = new SolidColorBrush(WpfColor.FromRgb(69, 21, 27));
            AlertBanner.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(239, 68, 68));
            AlertBannerText.Text = s.GuardState == GuardState.Cutoff
                ? s.GuardMessage
                : $"{s.Governor!.ActionSummary}: {s.Governor.Reason}";
            if (!_alarmMuted && (DateTime.UtcNow - _lastAlarmBeepUtc).TotalSeconds >= 3)
            {
                _lastAlarmBeepUtc = DateTime.UtcNow;
                SystemSounds.Exclamation.Play();
            }
        }
        else if (s.GuardState == GuardState.Warning || s.Governor?.State == GovernorState.Warning)
        {
            AlertBanner.Visibility = Visibility.Visible;
            AlertBanner.Background = new SolidColorBrush(WpfColor.FromRgb(66, 46, 15));
            AlertBanner.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(245, 158, 11));
            AlertBannerText.Text = s.GuardState == GuardState.Warning
                ? s.GuardMessage
                : $"{s.Governor!.ActionSummary}: {s.Governor.Reason}";
        }
        else if (!string.IsNullOrEmpty(_externalPlanWarningText))
        {
            AlertBanner.Visibility = Visibility.Visible;
            AlertBanner.Background = new SolidColorBrush(WpfColor.FromRgb(66, 46, 15));
            AlertBanner.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(245, 158, 11));
            AlertBannerText.Text = _externalPlanWarningText;
        }
        else
        {
            AlertBanner.Visibility = Visibility.Collapsed;
        }

        // CSV status
        LogStatusText.Text = _csvLogger.IsLogging
            ? $"CSV: {_csvLogger.RowCount} rows -> {System.IO.Path.GetFileName(_csvLogger.FilePath)}"
            : "CSV: Idle";

        RenderTrendChart();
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

    private void ApplyGuardInputs()
    {
        if (int.TryParse(CpuCutoffBox.Text, out int cpuCut))
        {
            cpuCut = Math.Clamp(cpuCut, 50, 110);
            _thermalGuard.CpuCutoffC = cpuCut;
            _thermalGuard.CpuWarnC = Math.Max(40, cpuCut - 4);
        }

        if (int.TryParse(GpuCutoffBox.Text, out int gpuCut))
        {
            gpuCut = Math.Clamp(gpuCut, 50, 100);
            _thermalGuard.GpuCutoffC = gpuCut;
            _thermalGuard.GpuWarnC = Math.Max(40, gpuCut - 3);
        }

        GovernorConfig cur = _governor.Config;
        int cw = int.TryParse(GovCpuWarnBox.Text, out int vcw) ? Math.Clamp(vcw, 45, 105) : cur.CpuWarnC;
        int cc = int.TryParse(GovCpuClampBox.Text, out int vcc) ? Math.Clamp(vcc, 50, 105) : cur.CpuClampC;
        int cs = int.TryParse(GovCpuStepBox.Text, out int vcs) ? Math.Clamp(vcs, 40, 100) : cur.CpuStepDownC;
        int gw = int.TryParse(GovGpuWarnBox.Text, out int vgw) ? Math.Clamp(vgw, 45, 95) : cur.GpuWarnC;
        int gc = int.TryParse(GovGpuClampBox.Text, out int vgc) ? Math.Clamp(vgc, 50, 95) : cur.GpuClampC;
        int gs = int.TryParse(GovGpuStepBox.Text, out int vgs) ? Math.Clamp(vgs, 40, 90) : cur.GpuStepDownC;

        _governor.UpdateConfig(cur with
        {
            CpuWarnC = cw,
            CpuClampC = cc,
            CpuStepDownC = cs,
            GpuWarnC = gw,
            GpuClampC = gc,
            GpuStepDownC = gs,
            LogOnly = true
        });
    }

    private void UpdateGovernorPanel(GovernorEvaluation gov)
    {
        GovStateText.Text = gov.State.ToString();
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
        int hSec = _governor.Config.ProjectionHorizonSec;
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
                    SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(completedCsv, _governor.Config);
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
        ApplyGuardInputs();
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

        SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(targetCsv, _governor.Config);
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
            _pollTimer.Interval = TimeSpan.FromMilliseconds(ms);
    }

    private void RefreshCurveBtn_Click(object sender, RoutedEventArgs e) => RefreshFanCurve();
    private void ToggleLogBtn_Click(object sender, RoutedEventArgs e) => ToggleCsvLogging();
    private void MuteAlarmBtn_Click(object sender, RoutedEventArgs e) => _alarmMuted = true;

    private void AckCutoffBtn_Click(object sender, RoutedEventArgs e)
    {
        _thermalGuard.ResetCutoff();
        _alarmMuted = false;
        AlertBanner.Visibility = Visibility.Collapsed;
    }

    private void AckFaultBtn_Click(object sender, RoutedEventArgs e)
    {
        _governor.AcknowledgeFault();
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
            _govLogger.Start(file, _governor.Config);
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
        string basePlan = BasePlanCombo.SelectedItem?.ToString() ?? WindowsPowerController.DefaultBasePlanName;
        return new CpuCapConfig
        {
            BasePlanName = basePlan,
            AcProfile = new CpuFreqCapProfile(ac0, ac1),
            BatteryProfile = new CpuFreqCapProfile(dc0, dc1),
            AutoReclaimExternalPlan = AutoReclaimPlanCheck.IsChecked == true
        };
    }

    private CpuCapConfig SaveCurrentCpuSettings()
    {
        CpuCapConfig cfg = ReadCpuCapConfigFromUi();
        AppSettingsStore.Save(cfg);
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
            _powerDebouncer.Reset();
            _lastExternalWarnedGuid = Guid.Empty;
            _externalPlanWarningText = null;

            OpenPowerEventLog();
            LogPowerEvent($"ENABLED power management: {ensure.Message} | PowerEventListener={_powerEventListener?.IsRegistered} ({_powerEventListener?.RegistrationError ?? "ok"})");
            StartPowerWatchdog(_originalPowerPlanGuid);
            ApplyConfiguredCpuCaps("enabled", runProbe: true);
        }
        else
        {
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
        ApplyConfiguredCpuCaps("manual apply", runProbe: true);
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

    private void ApplyConfiguredCpuCaps(string reason, bool runProbe = false)
    {
        if (!_managingPowerPlan || _managedPowerPlanGuid == Guid.Empty) return;

        var sw = Stopwatch.StartNew();
        CpuCapConfig cfg = ReadCpuCapConfigFromUi();
        bool onAc = _powerCtrl.IsOnAcPower() ?? true;
        CpuFreqCapProfile effAc = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc: true, governorClampActive: false);
        CpuFreqCapProfile effDc = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc: false, governorClampActive: false);
        var (acRes, dcRes) = _powerCtrl.ApplyProfileBothSources(_managedPowerPlanGuid, effAc, effDc);
        sw.Stop();
        _powerDebouncer.RecordApplied(onAc, DateTime.UtcNow);

        CpuCapApplyResult activeRes = onAc ? acRes : dcRes;
        ReclaimPlanBtn.Visibility = Visibility.Collapsed;
        _lastExternalWarnedGuid = Guid.Empty;
        _externalPlanWarningText = null;
        CpuPlanStatusText.Text = $"[{reason} {sw.ElapsedMilliseconds}ms] {activeRes.Message}";
        CpuPlanStatusText.Foreground = (acRes.Verified && dcRes.Verified)
            ? new SolidColorBrush(WpfColor.FromRgb(74, 222, 128))
            : new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));

        LogPowerEvent($"APPLY[{reason}] elapsed={sw.ElapsedMilliseconds}ms activeOn={(onAc ? "AC" : "Battery")} | AC={acRes.Message} | DC={dcRes.Message}");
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
                PlanEnsureResult ensure = _powerCtrl.EnsureAndActivateAorusPlan(
                    cfg.BasePlanName,
                    forceReclone: false,
                    fallbackOriginalGuid: _originalPowerPlanGuid.ToString());
                if (ensure.Success)
                {
                    _managedPowerPlanGuid = ensure.ManagedPlanGuid;
                    _lastExternalWarnedGuid = Guid.Empty;
                    _externalPlanWarningText = null;
                    LogPowerEvent($"AUTO-RECLAIM[{reason}] reclaimed from '{extName}' ({extGuid}) in {sw.ElapsedMilliseconds}ms");
                    ApplyConfiguredCpuCaps($"auto-reclaimed from {extName}", runProbe: true);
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

        CpuFreqCapProfile eff = WindowsPowerController.ComputeEffectiveCaps(cfg, onAc, governorClampActive: false);
        CpuCapApplyResult res = _powerCtrl.ApplyFrequencyCaps(_managedPowerPlanGuid, onAc, eff);
        sw.Stop();
        _powerDebouncer.RecordApplied(onAc, DateTime.UtcNow);

        CpuPlanStatusText.Text = $"[{reason} {sw.ElapsedMilliseconds}ms] {res.Message}";
        CpuPlanStatusText.Foreground = res.Verified
            ? new SolidColorBrush(WpfColor.FromRgb(74, 222, 128))
            : new SolidColorBrush(WpfColor.FromRgb(248, 113, 113));

        LogPowerEvent($"TRANSITION[{reason}] ({dec.Disposition}) elapsed={sw.ElapsedMilliseconds}ms source={(onAc ? "AC" : "Battery")} | {res.Message}");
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
        _powerDebouncer.Reset();
        _lastExternalWarnedGuid = Guid.Empty;
        _externalPlanWarningText = null;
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
        StopPowerWatchdogClean();
        ClosePowerEventLog();
    }

    private void StartPowerWatchdog(Guid originalPlanGuid)
    {
        StopPowerWatchdogClean();
        string? wdExe = ResolveWatchdogExePath();
        if (wdExe == null)
        {
            LogPowerEvent("WARNING: aorus-watchdog.exe not found; running without external power watchdog.");
            return;
        }

        string logsDir = GetLogsDirectory();
        int pid = Environment.ProcessId;
        _powerWatchdogStatePath = System.IO.Path.Combine(logsDir, $"watchdog-state-app-{pid}.json");
        _powerWatchdogHbPath = System.IO.Path.Combine(logsDir, $"watchdog-hb-app-{pid}.txt");
        string wdLogPath = System.IO.Path.Combine(logsDir, $"watchdog-app-{DateTime.Now:yyyyMMdd-HHmmss}.log");

        _powerWatchdogState = new WatchdogState
        {
            ParentPid = pid,
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            OriginalPowerPlanGuid = originalPlanGuid.ToString()
        };
        WatchdogProtocol.SaveState(_powerWatchdogStatePath, _powerWatchdogState);
        WatchdogProtocol.TouchHeartbeat(_powerWatchdogHbPath, DateTime.UtcNow);

        _powerWatchdogProc = Process.Start(new ProcessStartInfo(wdExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{_powerWatchdogStatePath}\" --heartbeat \"{_powerWatchdogHbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        LogPowerEvent(_powerWatchdogProc != null
            ? $"Started power watchdog PID={_powerWatchdogProc.Id} (origPlan={originalPlanGuid}, log={wdLogPath})"
            : "Failed to start aorus-watchdog.exe");
    }

    private void TouchPowerWatchdogHeartbeat()
    {
        if (!string.IsNullOrEmpty(_powerWatchdogHbPath))
            WatchdogProtocol.TouchHeartbeat(_powerWatchdogHbPath, DateTime.UtcNow);
    }

    private void StopPowerWatchdogClean()
    {
        if (_powerWatchdogState != null && !string.IsNullOrEmpty(_powerWatchdogStatePath))
            WatchdogProtocol.SaveState(_powerWatchdogStatePath, _powerWatchdogState with { CleanExit = true });
        _powerWatchdogProc?.Dispose();
        _powerWatchdogProc = null;
        _powerWatchdogState = null;
        _powerWatchdogStatePath = null;
        _powerWatchdogHbPath = null;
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
        RestoreManagedPowerPlan();
        if (_gpuClocksLocked)
        {
            _ = GpuClockController.ResetGpuClocks(GpuClockController.GetDefaultMarkerPath());
            _gpuClocksLocked = false;
        }
        if (_originalGpuPowerLimitWatts.HasValue)
        {
            _ = GpuClockController.RestoreGpuPowerLimit(_originalGpuPowerLimitWatts.Value, GpuClockController.GetDefaultMarkerPath());
            _originalGpuPowerLimitWatts = null;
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
}
