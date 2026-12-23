using AorusControl.App.ViewModels;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.App.Services;

/// <summary>
/// Pure read-only preview payload. Contains zero coordinator, watchdog,
/// reconciler, hardware adapter, or temp-file references.
/// </summary>
public sealed record SwissPreviewPayload(
    WorkstationPage Page,
    AppSettingsV2 Settings,
    DynamicThermalFloorTracker DynamicFloor,
    HardwareDesiredState? DesiredState,
    ProfileReadbackReport Readback,
    IReadOnlyList<TelemetrySnapshot> History,
    TelemetrySnapshot Latest,
    ThermalGuard Guard,
    bool WatchdogRunning,
    bool IsGovernorArmed,
    GovernorState GovernorState,
    string ActiveOverridesSummary,
    bool HasOwnedOverride,
    int? ActiveLadderDuty,
    bool IsAdmin,
    bool ManagingPlan,
    bool CutoffLatched,
    bool CutoffFlashHigh,
    string CutoffText,
    string? SecondaryAlert,
    IReadOnlyList<FanCurvePoint> FanCurve,
    int EventMarkCount,
    bool TestSessionActive = false,
    string? TestSessionBanner = null,
    SimulatedSensorOverride? SimOverride = null,
    string? ValidationError = null,
    string? CsvPath = null,
    int CsvRows = 0,
    string? GovPath = null,
    int GovEntries = 0,
    bool HotkeyRegistered = true,
    int HotkeyErrorCode = 0,
    IReadOnlyList<string>? RecentMarks = null,
    string? HotkeyDisplayLabel = null,
    string? HotkeyStatusMessage = null,
    bool HotkeyEnabled = true,
    LogFolderStats? PreviewLogStats = null,
    LogCleanupPlan? PreviewCleanupPlan = null,
    ForensicsSnapshot? PreviewForensics = null,
    SessionSummaryReport? PreviewAnalysisReport = null,
    FullCsvGuardCutoffScanResult? PreviewCutoffScan = null,
    AcBatteryDrainState? PreviewDrainState = null,
    AorusControl.Core.Hardware.ChargeWriteResult? PreviewChargeWrite = null,
    string? PreviewClockProbeText = null,
    string? PreviewPlanStatusText = null,
    IReadOnlyList<string>? PreviewBasePlans = null,
    bool PreviewInstallSecure = false,
    string? PreviewInstallMsg = null,
    bool PreviewAutostartInstalled = false,
    string? PreviewAutostartStatus = null,
    bool PreviewStartMinimized = true,
    bool PreviewAutoArmEnabled = false,
    bool PreviewBootLoopTripped = false,
    string? PreviewAutoArmStatus = null,
    string? PreviewBootRecoveryStatus = null,
    bool IsHardwareVerified = true,
    HardwareCompatibilityResult? PreviewHardwareCompat = null);

/// <summary>
/// Pure in-memory preview generator for Stage 6e visual QA.
/// NEVER constructs AppCoordinator, WatchdogSupervisor, HardwareReconciler,
/// any hardware adapter, temp files, or settings writes.
/// </summary>
public static class SwissBlueprintPreview
{
    public static SwissPreviewPayload Build(string presetName)
    {
        string key = presetName.Trim().ToLowerInvariant();
        var settings = AppSettingsV2.CreateDefault();
        var guard = new ThermalGuard { CpuWarnC = 88, CpuCutoffC = 92, GpuWarnC = 82, GpuCutoffC = 85, GpuHotspotCutoffC = 98 };
        var curve = BuildSampleCurve();
        var emptyFloor = new DynamicThermalFloorTracker();

        if (key == "overview-unverified-hw")
        {
            var ec = new EcTelemetry { IsAvailable = false, Error = "Unverified laptop model — read-only mode" };
            var gpu = MakeGpu(47, 8.2, 115.0, 420, 810, 5, "GpuIdle");
            var unvHistory = BuildHistory(48, "overview-normal");
            var unvLatest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(56, 51, 21.0, 52.0, 54.0), null, GuardState.Ok, "OK");
            unvHistory[^1] = unvLatest;
            var unvResult = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("LENOVO", "Legion Pro 5", "82WM", "LPCN44WW"));
            var unvRb = new ProfileReadbackReport([], false, "PREVIEW");
            return new SwissPreviewPayload(
                WorkstationPage.Overview, settings, emptyFloor, null, unvRb, unvHistory, unvLatest, guard,
                WatchdogRunning: false, IsGovernorArmed: false, GovernorState.Normal,
                ActiveOverridesSummary: "None (Unverified — Read-Only)", HasOwnedOverride: false, ActiveLadderDuty: null,
                IsAdmin: true, ManagingPlan: false, CutoffLatched: false, CutoffFlashHigh: false,
                CutoffText: "", SecondaryAlert: unvResult.StatusReason, FanCurve: [], EventMarkCount: 0,
                IsHardwareVerified: false,
                PreviewHardwareCompat: unvResult);
        }

        if (key == "overview-bios-mismatch")
        {
            var ec = MakeEc(56, 44, 2280, 2180, 68, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(43, 8.2, 115.0, 420, 810, 5, "GpuIdle");
            var bmHistory = BuildHistory(48, "overview-normal");
            var bmLatest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(55, 50, 21.0, 49.0, 51.0), null, GuardState.Ok, "OK");
            bmHistory[^1] = bmLatest;
            var bmResult = HardwareCompatibilityGate.Evaluate(new DmiSystemIdentity("GIGABYTE", "AORUS 16X ASG", "X6LASG", "FF5"));
            var bmRb = new ProfileReadbackReport([], false, "PREVIEW");
            return new SwissPreviewPayload(
                WorkstationPage.Overview, settings, emptyFloor, null, bmRb, bmHistory, bmLatest, guard,
                WatchdogRunning: false, IsGovernorArmed: false, GovernorState.Normal,
                ActiveOverridesSummary: "None (BIOS Lock — Read-Only)", HasOwnedOverride: false, ActiveLadderDuty: null,
                IsAdmin: true, ManagingPlan: false, CutoffLatched: false, CutoffFlashHigh: false,
                CutoffText: "", SecondaryAlert: bmResult.StatusReason, FanCurve: curve, EventMarkCount: 0,
                IsHardwareVerified: false,
                PreviewHardwareCompat: bmResult);
        }

        if (key == "power-stage7b-autostart-locked")
        {
            var ec = MakeEc(52, 42, 2220, 2120, 68, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(41, 4.8, 115.0, 240, 405, 8, "GpuIdle");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(53, 48, 18.2, 47.0, 49.0), null, GuardState.Ok, "OK") with
            {
                CompanionApps = new CompanionAppsStatus(false, true, false)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            return new SwissPreviewPayload(
                WorkstationPage.PowerBattery, settings, emptyFloor, null, rb, [snap], snap, guard,
                false, false, GovernorState.Normal, "None (Log-Only)", false, null,
                IsAdmin: true, ManagingPlan: false, false, false, "", null, curve, 0,
                PreviewDrainState: new AcBatteryDrainState(false, false, 0, 0.0),
                PreviewClockProbeText: "[12:14:02 | AC] P-pin peak/avg=3511/3488 MHz · E-pin peak/avg=2780/2744 MHz",
                PreviewPlanStatusText: "Idle (plan unmanaged — all writes route through the single-writer coordinator).",
                PreviewBasePlans: ["Gaming (3.6GHz Cap)", "Balanced"],
                PreviewInstallSecure: false,
                PreviewInstallMsg: "Autostart refused: elevated autostart requires install inside 'C:\\Program Files\\AorusControl'.",
                PreviewAutostartInstalled: false,
                PreviewAutostartStatus: "Not registered (blocked on portable/user-writable folder)",
                PreviewStartMinimized: true,
                PreviewAutoArmEnabled: false,
                PreviewBootLoopTripped: false,
                PreviewAutoArmStatus: "Auto-arm OFF (manual arm required each launch).",
                PreviewBootRecoveryStatus: "No stranded AorusControl power plan found.");
        }

        if (key == "power-stage7b-autostart-ready")
        {
            var ec = MakeEc(56, 44, 2290, 2190, 68, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(43, 5.4, 115.0, 240, 405, 8, "GpuIdle");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(57, 51, 20.4, 49.0, 51.0), null, GuardState.Ok, "OK") with
            {
                CompanionApps = new CompanionAppsStatus(false, false, false)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            return new SwissPreviewPayload(
                WorkstationPage.PowerBattery, settings, emptyFloor, null, rb, [snap], snap, guard,
                false, false, GovernorState.Normal, "None (Log-Only)", false, null,
                IsAdmin: true, ManagingPlan: false, false, false, "", null, curve, 0,
                PreviewDrainState: new AcBatteryDrainState(false, false, 0, 0.0),
                PreviewClockProbeText: "[12:18:40 | AC] P-pin peak/avg=3524/3495 MHz · E-pin peak/avg=2785/2750 MHz",
                PreviewPlanStatusText: "Idle (plan unmanaged — all writes route through the single-writer coordinator).",
                PreviewBasePlans: ["Gaming (3.6GHz Cap)", "Balanced"],
                PreviewInstallSecure: true,
                PreviewInstallMsg: "Secure %ProgramFiles% install verified (C:\\Program Files\\AorusControl).",
                PreviewAutostartInstalled: true,
                PreviewAutostartStatus: "Registered (elevated, start minimized · Delay PT5S · battery-safe)",
                PreviewStartMinimized: true,
                PreviewAutoArmEnabled: true,
                PreviewBootLoopTripped: true,
                PreviewAutoArmStatus: "BLOCKED by boot-loop breaker (>=2 unclean auto-armed boots). Manual arm or Reset Breaker required.",
                PreviewBootRecoveryStatus: "Boot plan recovery scrubbed stranded clamp caps on inactive managed plan.");
        }

        if (key == "power-normal-80")
        {
            var ec = MakeEc(54, 43, 2240, 2140, 68, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(42, 5.2, 115.0, 240, 405, 8, "GpuIdle");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(55, 49, 19.4, 48.0, 50.0), null, GuardState.Ok, "OK") with
            {
                CompanionApps = new CompanionAppsStatus(false, true, false)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            var chargeOk = new AorusControl.Core.Hardware.ChargeWriteResult(true, true, 4, 80, 4, 80, "Verified: Balanced (80%) (Policy=4, Stop=80%)");
            return new SwissPreviewPayload(
                WorkstationPage.PowerBattery, settings, emptyFloor, null, rb, [snap], snap, guard,
                false, false, GovernorState.Normal, "None (Log-Only)", false, null,
                true, false, false, false, "", null, curve, 0,
                PreviewDrainState: new AcBatteryDrainState(false, false, 0, 0.0),
                PreviewChargeWrite: chargeOk,
                PreviewClockProbeText: "[12:04:11 | AC] P-pin peak/avg=3511/3488 MHz · E-pin peak/avg=2780/2744 MHz",
                PreviewPlanStatusText: "Idle (plan unmanaged — all writes route through the single-writer coordinator).",
                PreviewBasePlans: ["Gaming (3.6GHz Cap)", "Balanced", "High performance"]);
        }

        if (key == "power-managed-ac-drain")
        {
            var ec = MakeEc(79, 73, 5980, 5650, 206, fixedOn: 1, fixedSpd: 206, dynGetter: 0);
            var gpu = MakeGpu(72, 102.4, 115.0, 2385, 8000, 0, "SwPwrCap");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(80, 78, 52.0, 79.5, 82.0), null, GuardState.Ok, "OK") with
            {
                Power = new PowerPlanTelemetry { OnAcPower = true, BatteryPercent = 76, BatteryRateWatts = -14.8, BatteryRemainingMWh = 60476, BatteryFullChargeMWh = 79574, ActivePlanName = "AorusControl", EcoreMaxFreqMHz = 2800, PcoreMaxFreqMHz = 3600 },
                CompanionApps = new CompanionAppsStatus(false, false, false)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            var chargeOk = new AorusControl.Core.Hardware.ChargeWriteResult(true, true, 4, 60, 4, 60, "Verified: Health (60%) (Policy=4, Stop=60%)");
            return new SwissPreviewPayload(
                WorkstationPage.PowerBattery, settings, emptyFloor, null, rb, [snap], snap, guard,
                true, true, GovernorState.Warning, "Fans 206/229 | Plan: AorusControl", true, null,
                true, true, false, false, "", "AC battery drain observed (-14.8 W while plugged into 230W AC).", curve, 2,
                PreviewDrainState: new AcBatteryDrainState(true, false, 180, 18.0),
                PreviewChargeWrite: chargeOk,
                PreviewClockProbeText: "[12:05:02 | AC] P-pin peak/avg=3598/3542 MHz · E-pin peak/avg=2796/2758 MHz",
                PreviewPlanStatusText: "Managed plan ACTIVE (base 'Gaming (3.6GHz Cap)') — locked while Governor armed.",
                PreviewBasePlans: ["Gaming (3.6GHz Cap)", "Balanced"]);
        }

        if (key == "power-nonadmin-mismatch")
        {
            var ec = new EcTelemetry { IsAvailable = false, Error = "Access denied — run as Admin", GpuTempSleeping = true, ChargePolicy = 4, ChargeStop = 80 };
            var gpu = new GpuTelemetry { IsAvailable = false, Error = "dGPU sleeping (D3cold)" };
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, new HwinfoTelemetry { IsAvailable = false }, null, GuardState.Ok, "OK") with
            {
                CompanionApps = new CompanionAppsStatus(true, true, false)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            var mismatch = new AorusControl.Core.Hardware.ChargeWriteResult(true, false, 4, 60, 4, 80, "Read-back mismatch: expected Policy=4, Stop=60; got Policy=4, Stop=80");
            return new SwissPreviewPayload(
                WorkstationPage.PowerBattery, settings, emptyFloor, null, rb, [snap], snap, guard,
                false, false, GovernorState.Normal, "None (Log-Only)", false, null,
                IsAdmin: false, ManagingPlan: false, false, false, "", null, curve, 0,
                PreviewDrainState: new AcBatteryDrainState(false, true, 0, 16.0),
                PreviewChargeWrite: mismatch,
                PreviewClockProbeText: "READ-ONLY: clock probe available (passive read); hardware writes require Admin.",
                PreviewPlanStatusText: "READ-ONLY: Run as Administrator to manage power plan or write battery charge limit.",
                PreviewBasePlans: ["Gaming (3.6GHz Cap)", "Balanced"]);
        }

        if (key == "logs-idle-clean")
        {
            var ec = MakeEc(55, 43, 2240, 2150, 68, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(42, 6.8, 115.0, 360, 810, 5, "GpuIdle");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(54, 49, 20.1, 48.0, 50.0), null, GuardState.Ok, "OK") with
            {
                CompanionApps = new CompanionAppsStatus(GccRunning: false, AutoPowerPlanRunning: true, AfterburnerRunning: false)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            var stats = new LogFolderStats(18, (long)(14.2 * 1024 * 1024), 7, 5, 4, 2, DateTime.Now.AddDays(-11), DateTime.Now);
            var forensics = new ForensicsSnapshot(
                false, null, null, 0, true, "Event Log readable — no real KP-41 events (Fast Startup excluded).",
                0, [], null, ["2026-12-21 01:48:13 | CPU=50C | GPU=38C 3.5W | Fans=4878/4627"],
                [], "No new unclean shutdown or stale watchdog state detected.");
            var cutScan = new FullCsvGuardCutoffScanResult { CsvPath = "telemetry-20261221-014000.csv", TotalRows = 387, CutoffRowCount = 0 };
            var rep = new SessionSummaryReport
            {
                CsvPath = "telemetry-20261221-014000.csv",
                RowCount = 387,
                EcCpuTempC = new(387, 50, 63.3, 71.0, 73.0),
                GpuTempC = new(387, 38, 57.3, 70.0, 72.0),
                GpuHotspotTempC = new(387, 44.5, 63.2, 74.0, 75.9)
            };
            return new SwissPreviewPayload(
                WorkstationPage.TelemetryLogs, settings, emptyFloor, null, rb, [snap], snap, guard,
                false, false, GovernorState.Normal, "None (Log-Only)", false, null,
                true, false, false, false, "", null, curve, 0,
                RecentMarks: ["[01:41:23] #1 B1_START (CPU 66°C / GPU 67°C)", "[01:46:17] #2 B2_LOAD_STOP (CPU 62°C / GPU 52°C)"],
                PreviewLogStats: stats, PreviewForensics: forensics, PreviewAnalysisReport: rep, PreviewCutoffScan: cutScan);
        }

        if (key == "logs-recording-cutoff-found")
        {
            var ec = MakeEc(86, 80, 6200, 5880, 229, fixedOn: 1, fixedSpd: 229, dynGetter: 0);
            var gpu = MakeGpu(79, 92.5, 115.0, 2220, 8000, 0, "None");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(87, 85, 48.0, 86.2, 89.0), null, GuardState.Ok, "OK") with
            {
                CompanionApps = new CompanionAppsStatus(GccRunning: true, AutoPowerPlanRunning: true, AfterburnerRunning: false)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            var stats = new LogFolderStats(26, (long)(38.6 * 1024 * 1024), 11, 7, 6, 2, DateTime.Now.AddDays(-24), DateTime.Now);
            var cands = Enumerable.Range(1, 6).Select(i => new LogCleanupCandidate($"telemetry-old-{i}.csv", $"telemetry-old-{i}.csv", (long)(1.4 * 1024 * 1024), DateTime.Now.AddDays(-20))).ToList();
            var plan = new LogCleanupPlan("Older than 14 day(s)", cands, cands.Sum(c => c.Bytes));
            var forensics = new ForensicsSnapshot(
                false, null, null, 0, true, "Event Log readable — 0 new KP-41 events.",
                0, [], null, ["2026-12-21 21:02:58 | CPU=84C | GPU=83C 91.2W | Fans=4900/4620"],
                [], "No new unclean shutdown detected.");
            var cutScan = new FullCsvGuardCutoffScanResult
            {
                CsvPath = "telemetry-20261217-210000.csv",
                TotalRows = 1480, CutoffRowCount = 3,
                FirstCutoffLocal = DateTime.Today.AddHours(21).AddMinutes(2).AddSeconds(58),
                FirstCutoffMessage = "CUTOFF: GPU 83°C >= 82°C — QUIT GAME / STOP LOAD NOW"
            };
            var rep = new SessionSummaryReport
            {
                CsvPath = "telemetry-20261217-210000.csv",
                RowCount = 1480,
                EcCpuTempC = new(1480, 52, 74.1, 83.0, 86.0),
                GpuTempC = new(1480, 44, 68.4, 81.0, 83.0),
                GpuHotspotTempC = new(1480, 50.0, 74.9, 86.5, 89.2),
                WouldWarnCount = 2, WouldClampCount = 1, WouldModerateClampCount = 1,
                Marks = [new EventMarkEntry(DateTime.Today.AddHours(21).AddMinutes(1), "P1_GAMING", 82, 83, 79, 85, 92, 46, 5900, 5600)],
                Triggers = [new GovernorTriggerEvent(DateTime.Today.AddHours(21).AddMinutes(2), "WouldClampPower", "Warning -> Clamp(Mod)", 86, 83, 0.35, 0.28, "on time")]
            };
            return new SwissPreviewPayload(
                WorkstationPage.TelemetryLogs, settings, emptyFloor, null, rb, [snap], snap, guard,
                true, true, GovernorState.Warning, "Fans 229/229", true, null,
                true, true, false, false, "", "GCC is running — verify fan mode is Normal before armed load tests.", curve, 3,
                CsvPath: "telemetry-20261222-113500.csv", CsvRows: 842,
                GovPath: "governor-20261222-113500.log", GovEntries: 14,
                RecentMarks: ["[11:36:12] #3 P1_GAMING (CPU 86°C / GPU 79°C)", "[11:35:04] #2 SCENE_LOAD (CPU 69°C / GPU 60°C)"],
                PreviewLogStats: stats, PreviewCleanupPlan: plan, PreviewForensics: forensics,
                PreviewAnalysisReport: rep, PreviewCutoffScan: cutScan);
        }

        if (key == "logs-nonadmin-forensics-hotkey-fail")
        {
            var ec = new EcTelemetry { IsAvailable = false, Error = "Access denied — run as Admin" };
            var gpu = MakeGpu(44, 7.2, 115.0, 390, 810, 5, "GpuIdle");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, new HwinfoTelemetry { IsAvailable = false }, null, GuardState.Ok, "OK") with
            {
                CompanionApps = new CompanionAppsStatus(GccRunning: false, AutoPowerPlanRunning: false, AfterburnerRunning: true)
            };
            var rb = new ProfileReadbackReport([], false, "PREVIEW");
            var stats = new LogFolderStats(9, (long)(6.1 * 1024 * 1024), 4, 2, 2, 1, DateTime.Now.AddDays(-5), DateTime.Now);
            var forensics = new ForensicsSnapshot(
                true, 4421, DateTime.Now.AddHours(-2), 0, false, "Access denied querying System Event Log.",
                1, ["watchdog-state-app-18440-stale.json"], "telemetry-20261222-093000.csv",
                [
                    "2026-12-22 09:32:10 | CPU=78C (Pkg 77C/44W) | GPU=72C 90.1W | Fans=5400/5100",
                    "2026-12-22 09:32:11 | CPU=79C (Pkg 78C/45W) | GPU=73C 91.4W | Fans=5450/5140",
                    "2026-12-22 09:32:12 | CPU=80C (Pkg 79C/46W) | GPU=74C 92.8W | Fans=5500/5200"
                ],
                [
                    "EC WMI sensors & fan flags cannot be read without Administrator.",
                    "Stale watchdog hardware failsafe restore requires Administrator.",
                    "Managed power plan cap inspection/scrubbing requires Administrator.",
                    "System Event Log (Kernel-Power 41) unavailable: Access denied querying System Event Log."
                ],
                "1 stale unrecovered watchdog state file(s) found.");
            return new SwissPreviewPayload(
                WorkstationPage.TelemetryLogs, settings, emptyFloor, null, rb, [snap], snap, guard,
                false, false, GovernorState.Normal, "None (Log-Only)", false, null,
                IsAdmin: false, ManagingPlan: false, false, false, "", null, curve, 0,
                HotkeyRegistered: false, HotkeyErrorCode: 1409,
                HotkeyDisplayLabel: "Ctrl+Shift+M",
                HotkeyStatusMessage: Win32HotkeyErrorDecoder.FormatFailure("Ctrl+Shift+M", 1409),
                HotkeyEnabled: true,
                PreviewLogStats: stats, PreviewForensics: forensics);
        }

        if (key == "safety-log-only")
        {
            var ec = MakeEc(56, 44, 2280, 2180, 68, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(43, 8.2, 115.0, 420, 810, 5, "GpuIdle");
            var eval = MakeGovEval(GovernorState.Normal, GovernorClampTier.None, "Below warning threshold — monitoring only.", 56, 0.0, 44, 0.0);
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(55, 50, 21.4, 49.2, 51.0), eval, GuardState.Ok, "OK");
            var safetyRb = new ProfileReadbackReport([], false, "PREVIEW");
            return new SwissPreviewPayload(
                WorkstationPage.ThermalSafety, settings, emptyFloor, null, safetyRb, [snap], snap, guard,
                WatchdogRunning: false, IsGovernorArmed: false, GovernorState.Normal,
                ActiveOverridesSummary: "None (Log-Only)", HasOwnedOverride: false, ActiveLadderDuty: null,
                IsAdmin: true, ManagingPlan: false, CutoffLatched: false, CutoffFlashHigh: false,
                CutoffText: "", SecondaryAlert: null, FanCurve: curve, EventMarkCount: 0);
        }

        if (key == "safety-armed-clamp-test-mode")
        {
            var testPreset = new TestSessionAlarmPreset("Test-Session 88/85/98°C", 84, 88, 81, 85, 98);
            var testGuard = new ThermalGuard();
            testGuard.ApplyEffectiveConfig(ThermalGuardTierResolver.Resolve(settings.ThermalGuard, armedProtectionActive: true, activeTestPreset: testPreset));
            var ec = MakeEc(93, 83, 6550, 6180, 229, fixedOn: 1, fixedSpd: 229, dynGetter: 0);
            var gpu = MakeGpu(82, 48.6, 115.0, 1500, 8000, 0, "SwPwrCap");
            var eval = MakeGovEval(GovernorState.Clamp, GovernorClampTier.Hard, "Hard Clamp active: CPU E2000/P2400 · GPU <=1500 MHz · Fans 229/229", 93, 0.22, 83, 0.12);
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(94, 93, 35.4, 88.2, 93.5), eval, GuardState.Ok, "OK") with
            {
                GovernorArmed = true,
                GuardTier = testGuard.ActiveTier.ToString()
            };
            var safetyRb = new ProfileReadbackReport([], false, "PREVIEW");
            var sim = new SimulatedSensorOverride { Enabled = true, CpuTempC = 99, GpuTempC = 89 };
            return new SwissPreviewPayload(
                WorkstationPage.ThermalSafety, settings, emptyFloor, null, safetyRb, [snap], snap, testGuard,
                WatchdogRunning: true, IsGovernorArmed: true, GovernorState.Clamp,
                ActiveOverridesSummary: "Fans 229/229 | CPU E2000/P2400 | GPU 210..1500", HasOwnedOverride: true, ActiveLadderDuty: null,
                IsAdmin: true, ManagingPlan: true, CutoffLatched: false, CutoffFlashHigh: false,
                CutoffText: "", SecondaryAlert: null, FanCurve: curve, EventMarkCount: 2,
                TestSessionActive: true,
                TestSessionBanner: "TEST-SESSION MODE ACTIVE (NON-PERSISTED — EXPIRES ON EXIT): Test-Session 88/85/98°C  |  Overrides Armed tier (97/89/100°C* · Adv 88/82°C)",
                SimOverride: sim);
        }

        if (key == "safety-fault-validation-err")
        {
            var ec = MakeEc(null, 60, 4600, 4400, 141, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(59, 41.0, 115.0, 1800, 8000, 0, "None");
            var eval = MakeGovEval(GovernorState.SensorFault, GovernorClampTier.None, "Missing CPU read >=5 s (nominal + up to 1 poll). Failsafe released overrides.", 0, 0, 59, 0);
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(62, 60, 26.0, 64.0, 67.0), eval, GuardState.Ok, "OK");
            var safetyRb = new ProfileReadbackReport([], false, "PREVIEW");
            var sim = new SimulatedSensorOverride { Enabled = true, SimulateMissingCpu = true };
            return new SwissPreviewPayload(
                WorkstationPage.ThermalSafety, settings, emptyFloor, null, safetyRb, [snap], snap, guard,
                WatchdogRunning: false, IsGovernorArmed: false, GovernorState.SensorFault,
                ActiveOverridesSummary: "None (Log-Only)", HasOwnedOverride: false, ActiveLadderDuty: null,
                IsAdmin: true, ManagingPlan: false, CutoffLatched: false, CutoffFlashHigh: false,
                CutoffText: "", SecondaryAlert: "SENSOR FAULT: CPU read missing >=5 s (nominal + up to 1 poll). Click Acknowledge Fault once sensor returns.",
                FanCurve: curve, EventMarkCount: 1,
                SimOverride: sim,
                ValidationError: "CPU ordering invalid (87/87/95): require StepDown < Warn < Clamp. No changes applied.");
        }

        if (key == "profiles-normal")
        {
            settings = (settings with { SelectedPowerProfile = PowerProfileId.Balanced, SelectedFanProfile = FanProfileMode.Fixed, FixedFanDuty = 180 }).Sanitize();
            var ec = MakeEc(55, 48, 5200, 4950, 180, fixedOn: 1, fixedSpd: 180, dynGetter: 0);
            var gpu = MakeGpu(47, 18.4, 115.0, 1200, 7000, 3, "None");
            var snap = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(56, 51, 22.1, 52.3, 54.0), null, GuardState.Ok, "OK");
            var desired = HardwareDesiredStateResolver.Resolve(
                settings, onAc: true,
                ProfileSafetyFloor.ResolveStatic(settings.SelectedPowerProfile, settings.SelectedFanProfile, settings.FixedFanDuty),
                null, governorActionsArmed: false, managePowerPlan: false, externalTurboPreExisting: false);
            var rb = new ProfileReadbackReport(
                [
                    new("Fans (EC)", "Fixed 180/229", "Fixed 180/229", IsMatch: true, IsUnavailable: false, "EC getter matches desired state."),
                    new("GPU Clock", "210..2100 MHz", "210..2100 MHz", IsMatch: true, IsUnavailable: false, "GPU lock/marker matches desired state."),
                    new("Dynamic Boost", "ON (Default)", "ON (getter=0)", IsMatch: true, IsUnavailable: false, "Inverted EC getter matches desired polarity."),
                    new("CPU Caps", "E2800/P3600 (AC)", "Unmanaged Plan", IsMatch: true, IsUnavailable: true, "Managed plan inactive.")
                ],
                HasAnyMismatch: false,
                SummaryBannerText: "VERIFIED: All live hardware read-backs match requested profile state.");
            return new SwissPreviewPayload(
                WorkstationPage.Profiles, settings, emptyFloor, desired, rb, [snap], snap, guard,
                WatchdogRunning: true, IsGovernorArmed: false, GovernorState.Normal,
                ActiveOverridesSummary: "Fans 180/229 | GPU 210..2100", HasOwnedOverride: true, ActiveLadderDuty: null,
                IsAdmin: true, ManagingPlan: false, CutoffLatched: false, CutoffFlashHigh: false,
                CutoffText: "", SecondaryAlert: null, FanCurve: curve, EventMarkCount: 0);
        }

        if (key == "profiles-floor-lift-mismatch")
        {
            settings = (settings with { SelectedPowerProfile = PowerProfileId.Cool, SelectedFanProfile = FanProfileMode.Quiet, FixedFanDuty = 90 }).Sanitize();
            var hotFloor = new DynamicThermalFloorTracker();
            var t0 = DateTime.UtcNow.AddSeconds(-10);
            var hotEc = MakeEc(81, 75, 5800, 5500, 194, fixedOn: 1, fixedSpd: 160, dynGetter: 0);
            var hotGpu = MakeGpu(74, 62.5, 115.0, 1800, 8000, 0, "None");
            FanSafetyResolution res = ProfileSafetyFloor.ResolveStatic(PowerProfileId.Cool, FanProfileMode.Quiet, 90);
            for (int i = 0; i <= 6; i++)
                res = hotFloor.Evaluate(t0.AddSeconds(i), hotEc, hotGpu, null, PowerProfileId.Cool, FanProfileMode.Quiet, 90);
            var desired = HardwareDesiredStateResolver.Resolve(
                settings, onAc: true, res, null, governorActionsArmed: false, managePowerPlan: false, externalTurboPreExisting: false);
            var rb = new ProfileReadbackReport(
                [
                    new("Fans (EC)", "Normal", "Fixed 160/229", IsMatch: false, IsUnavailable: false, "EC fan read-back mismatch: expected Normal, read Fixed 160/229."),
                    new("GPU Clock", "210..1800 MHz", "210..1800 MHz", IsMatch: true, IsUnavailable: false, "GPU lock/marker matches desired state."),
                    new("Dynamic Boost", "ON (Default)", "ON (getter=0)", IsMatch: true, IsUnavailable: false, "Inverted EC getter matches desired polarity."),
                    new("CPU Caps", "E2400/P3000 (AC)", "Unmanaged Plan", IsMatch: true, IsUnavailable: true, "Managed plan inactive.")
                ],
                HasAnyMismatch: true,
                SummaryBannerText: "MISMATCH: One or more hardware read-backs differ from requested profile state.");
            var snap = MakeSnapshot(DateTime.Now, hotEc, hotGpu, MakeHwinfo(82, 79, 44.2, 81.4, 86.0), null, GuardState.Ok, "OK");
            return new SwissPreviewPayload(
                WorkstationPage.Profiles, settings, hotFloor, desired, rb, [snap], snap, guard,
                WatchdogRunning: true, IsGovernorArmed: false, GovernorState.Normal,
                ActiveOverridesSummary: "GPU 210..1800", HasOwnedOverride: true, ActiveLadderDuty: null,
                IsAdmin: true, ManagingPlan: false, CutoffLatched: false, CutoffFlashHigh: false,
                CutoffText: "", SecondaryAlert: "EC fan read-back mismatch: expected Normal, read Fixed 160/229.",
                FanCurve: curve, EventMarkCount: 1);
        }

        // Overview 7-state gallery presets (pure values only)
        var history = BuildHistory(key == "overview-full-120" ? 120 : 48, key);
        TelemetrySnapshot latest = history[^1];
        string? secondary = null;
        bool cutoffLatched = false;
        bool cutoffFlash = false;
        string cutoffText = "";
        bool wdRunning = false;
        bool govArmed = false;
        GovernorState govState = GovernorState.Normal;
        string overrides = "None (Log-Only)";
        bool hasOwned = false;
        int? ladderDuty = null;
        bool managingPlan = false;

        if (key == "overview-warning")
        {
            var ec = MakeEc(84, 77, 6490, 6105, 229, fixedOn: 1, fixedSpd: 229, dynGetter: 0);
            var gpu = MakeGpu(76, 94.2, 115.0, 2250, 8000, 0, "PwrCap");
            var eval = MakeGovEval(GovernorState.Warning, GovernorClampTier.None, "Warning: projected CPU 96°C (+0.48°C/s) -> Fans 229/229", 84, 0.48, 77, 0.25);
            latest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(85, 84, 52.4, 83.7, 88.0), eval, GuardState.Ok, "OK");
            wdRunning = true; govArmed = true; govState = GovernorState.Warning; overrides = "Fans 229/229"; hasOwned = true;
        }
        else if (key == "overview-clamp-mod")
        {
            var ec = MakeEc(89, 80, 6512, 6140, 229, fixedOn: 1, fixedSpd: 229, dynGetter: 0);
            var gpu = MakeGpu(79, 64.1, 115.0, 1800, 8000, 0, "SwPwrCap");
            var eval = MakeGovEval(GovernorState.Clamp, GovernorClampTier.Moderate, "Moderate Clamp: CPU E2400/P3000 | GPU <=1800 MHz | Fans 229/229", 89, 0.30, 80, 0.15);
            latest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(90, 89, 41.2, 85.1, 89.5), eval, GuardState.Ok, "OK");
            wdRunning = true; govArmed = true; govState = GovernorState.Clamp; managingPlan = true;
            overrides = "Fans 229/229 | CPU E2400/P3000 | GPU 210..1800"; hasOwned = true;
        }
        else if (key == "overview-clamp-hard")
        {
            var ec = MakeEc(93, 83, 6550, 6180, 229, fixedOn: 1, fixedSpd: 229, dynGetter: 0);
            var gpu = MakeGpu(82, 48.6, 115.0, 1500, 8000, 0, "SwPwrCap");
            var eval = MakeGovEval(GovernorState.Clamp, GovernorClampTier.Hard, "Hard Clamp: CPU E2000/P2400 | GPU <=1500 MHz | Fans 229/229", 93, 0.22, 83, 0.12);
            latest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(94, 93, 35.4, 88.2, 93.5), eval, GuardState.Ok, "OK");
            wdRunning = true; govArmed = true; govState = GovernorState.Clamp; managingPlan = true;
            overrides = "Fans 229/229 | CPU E2000/P2400 | GPU 210..1500"; hasOwned = true;
        }
        else if (key == "overview-sensor-fault")
        {
            var ec = MakeEc(null, 62, 4800, 4600, 160, fixedOn: 0, fixedSpd: 0, dynGetter: 0);
            var gpu = MakeGpu(61, 45.0, 115.0, 1800, 8000, 0, "None");
            var eval = MakeGovEval(GovernorState.SensorFault, GovernorClampTier.None, "SensorFault: CPU read missing >=5 s -> failsafe released all overrides", 0, 0, 61, 0);
            latest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(68, 66, 28.0, 67.2, 70.0), eval, GuardState.Ok, "OK");
            secondary = "SENSOR FAULT: CPU EC read missing >=5 s (nominal + up to 1 poll). Failsafe released all owned overrides.";
            govState = GovernorState.SensorFault;
        }
        else if (key == "overview-cutoff")
        {
            var ec = MakeEc(93, 86, 6573, 6205, 229, fixedOn: 1, fixedSpd: 229, dynGetter: 0);
            var gpu = MakeGpu(85, 98.4, 115.0, 2100, 8000, 0, "Thermal");
            var eval = MakeGovEval(GovernorState.Clamp, GovernorClampTier.Hard, "Hard Clamp holding — thermal limit breached", 93, 0.35, 86, 0.28);
            cutoffLatched = true; cutoffFlash = true;
            cutoffText = "THERMAL CUTOFF LATCHED: CPU 93°C >= 92°C & GPU 86°C >= 85°C — REDUCE LOAD / ACKNOWLEDGE";
            latest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(94, 93, 61.0, 96.4, 94.0), eval, GuardState.Cutoff, cutoffText);
            wdRunning = true; govArmed = true; govState = GovernorState.Clamp; managingPlan = true;
            overrides = "Fans 229/229 | CPU E2000/P2400 | GPU 210..1500"; hasOwned = true;
        }
        else if (key == "overview-dgpu-sleep")
        {
            var ec = new EcTelemetry
            {
                IsAvailable = true, CpuTempC = 48, GpuTempC = null, GpuTempSleeping = true,
                Fan1Rpm = 0, Fan2Rpm = 0, CpuFanDutyRaw = 0, GpuFanDutyRaw = 0,
                AutoFanStatus = 0, FixedFanStatus = 0, StepFanStatus = 0, NvThermalTarget = 1,
                DynamicBoostStatus = 0, AiBoostStatus = 0, FixedFanSpeed = 0, ChargeStop = 80, ChargePolicy = 4,
                InferredFanMode = "Quiet"
            };
            var gpu = new GpuTelemetry { IsAvailable = false, Error = "dGPU sleeping (D3cold)" };
            latest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(49, 45, 9.8, null, null), null, GuardState.Ok, "OK");
        }
        else
        {
            var ec = MakeEc(72, 68, 5710, 5402, 183, fixedOn: 1, fixedSpd: 183, dynGetter: 0);
            var gpu = MakeGpu(67, 89.4, 115.0, 2190, 8000, 0, "None");
            var eval = MakeGovEval(GovernorState.Normal, GovernorClampTier.None, "Ladder holding Rung1 (183/229) — steady state", 72, 0.01, 68, 0.0);
            latest = MakeSnapshot(DateTime.Now, ec, gpu, MakeHwinfo(73, 71, 39.6, 74.8, 79.0), eval, GuardState.Ok, "OK");
            wdRunning = true; govArmed = true; govState = GovernorState.Normal;
            overrides = "Fans Ladder(183)"; hasOwned = true; ladderDuty = 183;
        }

        history[^1] = latest;
        var dummyRb = new ProfileReadbackReport([], HasAnyMismatch: false, SummaryBannerText: "PREVIEW");
        return new SwissPreviewPayload(
            WorkstationPage.Overview, settings, emptyFloor, null, dummyRb, history, latest, guard,
            wdRunning, govArmed, govState, overrides, hasOwned, ladderDuty,
            IsAdmin: true, ManagingPlan: managingPlan,
            CutoffLatched: cutoffLatched, CutoffFlashHigh: cutoffFlash, CutoffText: cutoffText,
            SecondaryAlert: secondary, FanCurve: curve, EventMarkCount: key == "overview-full-120" ? 3 : 1);
    }

    private static List<TelemetrySnapshot> BuildHistory(int count, string key)
    {
        var list = new List<TelemetrySnapshot>(count);
        DateTime start = DateTime.Now.AddSeconds(-count);
        for (int i = 0; i < count; i++)
        {
            double frac = i / (double)Math.Max(1, count - 1);
            int cpu;
            int gpu;
            double pwr;
            int duty;
            if (key == "overview-dgpu-sleep")
            {
                cpu = 46 + (int)(Math.Sin(i * 0.25) * 3); gpu = 0; pwr = 0; duty = 0;
            }
            else if (key == "overview-full-120")
            {
                if (frac < 0.25) { cpu = (int)(54 + frac * 140); gpu = (int)(48 + frac * 120); pwr = 12 + frac * 340; duty = 80 + (int)(frac * 360); }
                else if (frac < 0.48) { cpu = 88 + (i % 4); gpu = 81 + (i % 3); pwr = 98 + Math.Sin(i * 0.5) * 6; duty = 229; }
                else if (frac < 0.68) { cpu = 76 - (int)((frac - 0.48) * 30); gpu = 69 - (int)((frac - 0.48) * 20); pwr = 54 + Math.Sin(i * 0.4) * 5; duty = 229; }
                else { cpu = 72 + (i % 2); gpu = 67 + (i % 2); pwr = 89 + Math.Sin(i * 0.35) * 4; duty = 183; }
            }
            else
            {
                int targetCpu = key == "overview-cutoff" ? 93 : (key == "overview-clamp-hard" ? 93 : (key == "overview-clamp-mod" ? 89 : 84));
                int targetGpu = key == "overview-cutoff" ? 85 : (key == "overview-clamp-hard" ? 82 : (key == "overview-clamp-mod" ? 79 : 76));
                cpu = (int)(58 + (targetCpu - 58) * Math.Min(1.0, frac * 1.2) + Math.Sin(i * 0.4) * 1.5);
                gpu = (int)(50 + (targetGpu - 50) * Math.Min(1.0, frac * 1.2) + Math.Cos(i * 0.35) * 1.2);
                pwr = key == "overview-clamp-hard" ? 48 + Math.Sin(i * 0.3) * 4 : (key == "overview-clamp-mod" ? 64 + Math.Sin(i * 0.3) * 5 : 94 + Math.Sin(i * 0.3) * 6);
                duty = (int)(90 + (229 - 90) * Math.Min(1.0, frac * 1.4));
            }

            var ec = key == "overview-dgpu-sleep"
                ? new EcTelemetry { IsAvailable = true, CpuTempC = cpu, GpuTempSleeping = true, CpuFanDutyRaw = 0, GpuFanDutyRaw = 0, NvThermalTarget = 1, InferredFanMode = "Quiet" }
                : MakeEc(cpu, gpu, duty * 28, duty * 26, duty, fixedOn: duty >= 183 ? 1 : 0, fixedSpd: duty, dynGetter: 0);
            var gp = key == "overview-dgpu-sleep"
                ? new GpuTelemetry { IsAvailable = false }
                : MakeGpu(gpu, pwr, 115.0, 2100, 8000, 0, "None");
            list.Add(MakeSnapshot(start.AddSeconds(i), ec, gp, MakeHwinfo(cpu + 1, cpu, 35.0, key == "overview-dgpu-sleep" ? null : gpu + 6.5, key == "overview-dgpu-sleep" ? null : gpu + 10.0), null, GuardState.Ok, "OK"));
        }
        return list;
    }

    private static EcTelemetry MakeEc(int? cpu, int? gpu, int r1, int r2, int duty, int fixedOn, int fixedSpd, int dynGetter) => new()
    {
        IsAvailable = true, CpuTempC = cpu, GpuTempC = gpu, Fan1Rpm = r1, Fan2Rpm = r2,
        CpuFanDutyRaw = duty, GpuFanDutyRaw = duty, AutoFanStatus = 0, FixedFanStatus = fixedOn,
        StepFanStatus = 0, NvThermalTarget = 0, DynamicBoostStatus = dynGetter, AiBoostStatus = 0,
        FixedFanSpeed = fixedSpd, ChargeStop = 80, ChargePolicy = 4, BatteryRsoc = 80,
        InferredFanMode = fixedOn == 1 ? "Fixed" : "Normal"
    };

    private static GpuTelemetry MakeGpu(int temp, double watts, double limit, int clk, int mem, int pstate, string throttle) => new()
    {
        IsAvailable = true, Name = "RTX 4070 Laptop GPU", TempC = temp, PowerWatts = watts, EnforcedPowerLimitWatts = limit,
        GraphicsClockMHz = clk, MemoryClockMHz = mem, PState = pstate, ThrottleReasonsSummary = throttle
    };

    private static HwinfoTelemetry MakeHwinfo(double pkg, double coreMax, double pkgW, double? hs, double? memJunc) => new()
    {
        IsAvailable = true, CpuPackageTempC = pkg, CoreMaxTempC = coreMax, CpuPackagePowerW = pkgW,
        GpuHotspotTempC = hs, GpuMemoryJunctionTempC = memJunc, ThrottleSummary = "None"
    };

    private static GovernorEvaluation MakeGovEval(GovernorState state, GovernorClampTier tier, string reason, double cpu, double cpuSlope, double gpu, double gpuSlope) => new()
    {
        TimestampUtc = DateTime.UtcNow, TimestampLocal = DateTime.Now, State = state, ClampTier = tier,
        Reason = reason, ActionSummary = state.ToString(),
        Cpu = new ChannelTrend((int)Math.Round(cpu), cpu, cpuSlope, cpu + cpuSlope * 10, 10),
        Gpu = new ChannelTrend((int)Math.Round(gpu), gpu, gpuSlope, gpu + gpuSlope * 10, 10),
        OnAcPower = true
    };

    private static TelemetrySnapshot MakeSnapshot(DateTime localTs, EcTelemetry ec, GpuTelemetry gpu, HwinfoTelemetry hw, GovernorEvaluation? eval, GuardState gs, string gm) => new()
    {
        TimestampUtc = localTs.ToUniversalTime(), TimestampLocal = localTs,
        Ec = ec, Gpu = gpu, Hwinfo = hw, Governor = eval, GuardState = gs, GuardMessage = gm,
        Power = new PowerPlanTelemetry { OnAcPower = true, BatteryPercent = 80, BatteryRateWatts = 0.0, BatteryRemainingMWh = 63703, BatteryFullChargeMWh = 79574, ActivePlanName = "Gaming (3.6GHz Cap)", EcoreMaxFreqMHz = 2800, PcoreMaxFreqMHz = 3600 },
        CpuClocks = new CpuClockTelemetry { IsAvailable = true, PcoreMaxMHz = 3511, EcoreMaxMHz = 2780 }
    };

    private static List<FanCurvePoint> BuildSampleCurve() =>
    [
        new(0, 0, 57), new(1, 50, 68), new(2, 53, 80), new(3, 56, 91), new(4, 59, 103),
        new(5, 62, 114), new(6, 65, 125), new(7, 68, 137), new(8, 71, 148), new(9, 74, 160),
        new(10, 77, 171), new(11, 80, 183), new(12, 83, 194), new(13, 86, 206), new(14, 89, 229)
    ];
}
