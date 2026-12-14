using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using AorusControl.Core.Hardware;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.Cli;

internal static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintHelp();
            return 0;
        }

        bool once = false;
        bool cli = false;
        bool diff = false;
        bool governor = false;
        bool testFanWatchdog = false;
        bool verifyCpuCaps = false;
        bool testPowerWatchdog = false;
        bool reclonePlan = false;
        bool verifyGpuLock = false;
        bool testGpuWatchdog = false;
        bool testGpuPowerLimit = false;
        bool checkStaleGpuLock = false;
        bool sampleCpuTemp = false;
        bool checkCrash = false;
        bool replayGovernor = false;
        bool listHwinfoTemps = false;
        string? analyzeSessionCsv = null;
        string? hwinfoCsvPath = null;
        string? basePlanName = null;
        int fanDuty = 180;
        int gpuMaxClock = GpuClockController.DefaultTestLockMaxMHz;
        int gpuPowerWatts = 95;
        int sampleCount = 10;
        bool setChargeFull = false;
        int? setChargeLimit = null;
        bool noNvml = false;
        int? intervalMs = null;
        int cpuCutoff = 92;
        int gpuCutoff = 85;
        int cpuWarn = 87;
        int cpuClamp = 95;
        int cpuStepDown = 80;
        int gpuWarn = 80;
        int gpuClamp = 85;
        int gpuStepDown = 75;
        string? logPath = null;
        string? csvPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--help":
                case "-h":
                    PrintHelp();
                    return 0;
                case "--once":
                    once = true;
                    break;
                case "--cli":
                    cli = true;
                    break;
                case "--diff":
                    diff = true;
                    break;
                case "--governor":
                    governor = true;
                    break;
                case "--test-fan-watchdog":
                    testFanWatchdog = true;
                    break;
                case "--verify-cpu-caps":
                    verifyCpuCaps = true;
                    break;
                case "--test-power-watchdog":
                    testPowerWatchdog = true;
                    break;
                case "--reclone-plan":
                    reclonePlan = true;
                    break;
                case "--base-plan" when i + 1 < args.Length:
                    basePlanName = args[++i];
                    break;
                case "--verify-gpu-lock":
                    verifyGpuLock = true;
                    break;
                case "--test-gpu-watchdog":
                    testGpuWatchdog = true;
                    break;
                case "--test-gpu-power-limit":
                    testGpuPowerLimit = true;
                    break;
                case "--check-stale-gpu-lock":
                    checkStaleGpuLock = true;
                    break;
                case "--sample-cpu-temp":
                    sampleCpuTemp = true;
                    break;
                case "--samples" when i + 1 < args.Length && int.TryParse(args[++i], out int sc):
                    sampleCount = Math.Clamp(sc, 1, 30);
                    break;
                case "--check-crash":
                    checkCrash = true;
                    break;
                case "--analyze-session" when i + 1 < args.Length:
                    analyzeSessionCsv = args[++i];
                    break;
                case "--replay-governor":
                    replayGovernor = true;
                    break;
                case "--list-hwinfo-temps":
                    listHwinfoTemps = true;
                    break;
                case "--hwinfo-csv" when i + 1 < args.Length:
                    hwinfoCsvPath = args[++i];
                    break;
                case "--max-clock" when i + 1 < args.Length && int.TryParse(args[++i], out int gmc):
                    gpuMaxClock = Math.Clamp(gmc, GpuClockController.MinSupportedClockMHz, GpuClockController.DefaultTestLockMaxMHz);
                    break;
                case "--watts" when i + 1 < args.Length && int.TryParse(args[++i], out int gw):
                    gpuPowerWatts = Math.Clamp(gw, 45, 140);
                    break;
                case "--duty" when i + 1 < args.Length && int.TryParse(args[++i], out int d):
                    fanDuty = d;
                    break;
                case "--set-charge-full":
                    setChargeFull = true;
                    break;
                case "--set-charge-limit" when i + 1 < args.Length && int.TryParse(args[++i], out int pct):
                    setChargeLimit = pct;
                    break;
                case "--no-nvml":
                    noNvml = true;
                    break;
                case "--interval" when i + 1 < args.Length && int.TryParse(args[++i], out int ms):
                    intervalMs = Math.Clamp(ms, 200, 60000);
                    break;
                case "--cpu-cutoff" when i + 1 < args.Length && int.TryParse(args[++i], out int cc):
                    cpuCutoff = Math.Clamp(cc, 50, 110);
                    break;
                case "--gpu-cutoff" when i + 1 < args.Length && int.TryParse(args[++i], out int gc):
                    gpuCutoff = Math.Clamp(gc, 50, 100);
                    break;
                case "--cpu-warn" when i + 1 < args.Length && int.TryParse(args[++i], out int cw):
                    cpuWarn = Math.Clamp(cw, 45, 105);
                    break;
                case "--cpu-clamp" when i + 1 < args.Length && int.TryParse(args[++i], out int ccl):
                    cpuClamp = Math.Clamp(ccl, 50, 105);
                    break;
                case "--cpu-stepdown" when i + 1 < args.Length && int.TryParse(args[++i], out int csd):
                    cpuStepDown = Math.Clamp(csd, 40, 100);
                    break;
                case "--gpu-warn" when i + 1 < args.Length && int.TryParse(args[++i], out int gw):
                    gpuWarn = Math.Clamp(gw, 45, 95);
                    break;
                case "--gpu-clamp" when i + 1 < args.Length && int.TryParse(args[++i], out int gcl):
                    gpuClamp = Math.Clamp(gcl, 50, 95);
                    break;
                case "--gpu-stepdown" when i + 1 < args.Length && int.TryParse(args[++i], out int gsd):
                    gpuStepDown = Math.Clamp(gsd, 40, 90);
                    break;
                case "--log" when i + 1 < args.Length:
                    logPath = args[++i];
                    break;
                case "--csv" when i + 1 < args.Length:
                    csvPath = args[++i];
                    break;
                default:
                    Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                    PrintHelp();
                    return 2;
            }
        }

        int modeCount = (once ? 1 : 0) + (cli ? 1 : 0) + (diff ? 1 : 0) + (governor ? 1 : 0)
                      + (testFanWatchdog ? 1 : 0) + (verifyCpuCaps ? 1 : 0) + (testPowerWatchdog ? 1 : 0)
                      + (reclonePlan ? 1 : 0) + (verifyGpuLock ? 1 : 0) + (testGpuWatchdog ? 1 : 0)
                      + (testGpuPowerLimit ? 1 : 0) + (checkStaleGpuLock ? 1 : 0) + (sampleCpuTemp ? 1 : 0)
                      + (checkCrash ? 1 : 0) + (listHwinfoTemps ? 1 : 0) + (!string.IsNullOrWhiteSpace(analyzeSessionCsv) ? 1 : 0)
                      + (setChargeFull ? 1 : 0) + (setChargeLimit.HasValue ? 1 : 0);
        if (modeCount != 1)
        {
            Console.Error.WriteLine("Specify exactly one mode.");
            PrintHelp();
            return 2;
        }

        if (checkCrash)
            return RunCheckCrash();

        if (listHwinfoTemps)
            return RunListHwinfoTemps();

        if (!string.IsNullOrWhiteSpace(analyzeSessionCsv))
            return RunAnalyzeSession(analyzeSessionCsv, hwinfoCsvPath, replayGovernor);

        if (sampleCpuTemp)
            return RunSampleCpuTemp(sampleCount, noNvml);

        if (setChargeFull || setChargeLimit.HasValue)
            return RunSetCharge(setChargeLimit, setChargeFull);

        if (testFanWatchdog)
            return RunTestFanWatchdog(fanDuty);

        if (verifyCpuCaps)
            return RunVerifyCpuCaps();

        if (testPowerWatchdog)
            return RunTestPowerWatchdog();

        if (reclonePlan)
            return RunReclonePlan(basePlanName);

        if (verifyGpuLock)
            return RunVerifyGpuLock(gpuMaxClock);

        if (testGpuWatchdog)
            return RunTestGpuWatchdog(gpuMaxClock);

        if (testGpuPowerLimit)
            return RunTestGpuPowerLimit(gpuPowerWatts);

        if (checkStaleGpuLock)
            return RunCheckStaleGpuLock();

        if (diff)
            return RunDiffWatcher(intervalMs ?? 500, logPath, noNvml);

        if (governor)
        {
            var govCfg = new GovernorConfig
            {
                CpuWarnC = cpuWarn,
                CpuClampC = cpuClamp,
                CpuStepDownC = cpuStepDown,
                GpuWarnC = gpuWarn,
                GpuClampC = gpuClamp,
                GpuStepDownC = gpuStepDown,
                LogOnly = true
            };
            return RunGovernorLogOnly(intervalMs ?? 1000, govCfg, logPath, csvPath, noNvml);
        }

        return RunTelemetry(once, intervalMs ?? 1000, cpuCutoff, gpuCutoff, logPath, noNvml);
    }

    private static int RunSetCharge(int? stopPercent, bool fullCapacity)
    {
        if (stopPercent.HasValue &&
            (stopPercent.Value < GigabyteWmiWriter.MinChargeStopPercent ||
             stopPercent.Value > GigabyteWmiWriter.MaxChargeStopPercent))
        {
            Console.Error.WriteLine(
                $"Invalid charge stop limit {stopPercent.Value}%. Must be between {GigabyteWmiWriter.MinChargeStopPercent} and {GigabyteWmiWriter.MaxChargeStopPercent}.");
            return 2;
        }

        using var reader = new GigabyteWmiReader();
        using var writer = new GigabyteWmiWriter();

        ChargeWriteResult res = fullCapacity
            ? writer.SetFullCapacity(reader)
            : writer.SetChargeLimit(stopPercent!.Value, reader);

        Console.WriteLine($"Requested : Policy={res.RequestedPolicy}, Stop={res.RequestedStop}%");
        Console.WriteLine($"Read-Back : Policy={res.ActualPolicy?.ToString() ?? "--"}, Stop={res.ActualStop?.ToString() ?? "--"}%");
        Console.WriteLine($"Result    : {res.Message}");
        return (res.Success && res.Verified) ? 0 : 1;
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static int RunTelemetry(bool once, int intervalMs, int cpuCutoff, int gpuCutoff, string? logPath, bool noNvml)
    {
        using var wmi = new GigabyteWmiReader();
        using var nvml = noNvml ? null : new NvmlReader();
        using var clockReader = new PassiveCoreClockReader();
        using var hwinfoReader = new HwinfoSharedMemoryReader();
        var companionDetector = new CompanionProcessDetector();
        var powerReader = new WindowsPowerReader();
        var guard = new ThermalGuard
        {
            CpuWarnC = Math.Max(40, cpuCutoff - 4),
            CpuCutoffC = cpuCutoff,
            GpuWarnC = Math.Max(40, gpuCutoff - 3),
            GpuCutoffC = gpuCutoff
        };
        using var logger = new CsvTelemetryLogger();

        if (!string.IsNullOrWhiteSpace(logPath))
        {
            logger.Start(logPath);
            Console.WriteLine($"Logging CSV to: {logger.FilePath}");
        }

        if (once)
        {
            TelemetrySnapshot snap = Capture(wmi, nvml, powerReader, clockReader, hwinfoReader, companionDetector, guard);
            logger.Write(snap);
            PrintSnapshotBlock(snap, wmi);
            return 0;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        Console.WriteLine($"AORUS 16X ASG Read-Only Monitor | Admin={IsAdministrator()} | Interval={intervalMs}ms | Cutoffs: CPU>={cpuCutoff}C GPU>={gpuCutoff}C");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine("Time     | CPU  | GPU(EC/NV) | Power/Lim    | Clock   | Fans RPM    | Mode         | Guard");
        Console.WriteLine(new string('-', 98));

        while (!cts.Token.IsCancellationRequested)
        {
            TelemetrySnapshot snap = Capture(wmi, nvml, powerReader, clockReader, hwinfoReader, companionDetector, guard);
            logger.Write(snap);

            string time = snap.TimestampLocal.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            string cpu = snap.Ec.CpuTempC.HasValue ? $"{snap.Ec.CpuTempC,3}C" : "  --";
            string gEc = snap.Ec.GpuTempC.HasValue ? $"{snap.Ec.GpuTempC,2}" : "--";
            string gNv = snap.Gpu.TempC.HasValue ? $"{snap.Gpu.TempC,2}" : "--";
            string pwr = snap.Gpu.PowerWatts.HasValue ? $"{snap.Gpu.PowerWatts,5:F1}" : "   --";
            string lim = snap.Gpu.EnforcedPowerLimitWatts.HasValue ? $"{snap.Gpu.EnforcedPowerLimitWatts,5:F1}W" : "   --W";
            string clk = snap.Gpu.GraphicsClockMHz.HasValue ? $"{snap.Gpu.GraphicsClockMHz,4}MHz" : "  --MHz";
            string r1 = snap.Ec.Fan1Rpm.HasValue ? $"{snap.Ec.Fan1Rpm,4}" : "  --";
            string r2 = snap.Ec.Fan2Rpm.HasValue ? $"{snap.Ec.Fan2Rpm,4}" : "  --";
            string mode = snap.Ec.IsAvailable ? snap.Ec.InferredFanMode : "EC:NoAdmin";

            Console.WriteLine($"{time} | {cpu} |   {gEc} / {gNv}C  | {pwr}/{lim} | {clk} | {r1}/{r2} | {mode,-12} | {snap.GuardMessage}");

            if (snap.GuardState == GuardState.Cutoff)
            {
                try { Console.Beep(1000, 350); } catch { /* ignore */ }
            }

            try
            {
                Task.Delay(intervalMs, cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        return 0;
    }

    private static int RunDiffWatcher(int intervalMs, string? logPath, bool noNvml)
    {
        string resolvedLog = string.IsNullOrWhiteSpace(logPath)
            ? Path.Combine(AppContext.BaseDirectory, "logs", $"gcc-diff-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : logPath;

        string? dir = Path.GetDirectoryName(resolvedLog);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        using var fs = new FileStream(resolvedLog, FileMode.Create, FileAccess.Write, FileShare.Read);
        using var logWriter = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var ioSync = new object();

        void Emit(string line)
        {
            lock (ioSync)
            {
                Console.WriteLine(line);
                logWriter.WriteLine(line);
                logWriter.Flush();
            }
        }

        using var wmi = new GigabyteWmiReader();
        using var nvml = noNvml ? null : new NvmlReader();
        var powerReader = new WindowsPowerReader();
        double? lastLimitW = null;

        Dictionary<string, string> baseline = StateDiffer.BuildFullConfigState(
            wmi, nvml, powerReader, ref lastLimitW,
            out string? wmiError, out IReadOnlyCollection<string> unsupported);

        Emit($"AORUS 16X ASG -- GCC Toggle Diff Watcher (Read-Only) | {DateTime.Now:yyyy-MM-dd HH:mm:ss} | Admin={IsAdministrator()} | Interval={intervalMs}ms");
        Emit($"Log file: {resolvedLog}");
        if (!string.IsNullOrEmpty(wmiError))
            Emit($"[WMI WARNING] {wmiError}");
        if (unsupported.Count > 0)
            Emit($"[WMI UNSUPPORTED] {string.Join(", ", unsupported)}");

        Emit("=== BASELINE ===");
        foreach (var kv in baseline)
            Emit($"  {kv.Key,-28} = {kv.Value}");
        Emit("=== WATCHING FOR CHANGES (type a marker + Enter anytime, Ctrl+C to stop) ===");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        if (!Console.IsInputRedirected)
        {
            _ = Task.Run(() =>
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    string? input = Console.ReadLine();
                    if (input == null) break;
                    string trimmed = input.Trim();
                    if (trimmed.Length > 0)
                        Emit($"[{DateTime.Now:HH:mm:ss.fff}] === MARKER: {trimmed} ===");
                }
            }, cts.Token);
        }

        Dictionary<string, string> previous = baseline;
        while (!cts.Token.IsCancellationRequested)
        {
            try
            {
                Task.Delay(intervalMs, cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                break;
            }

            Dictionary<string, string> current = StateDiffer.BuildFullConfigState(
                wmi, nvml, powerReader, ref lastLimitW,
                out string? pollErr, out _);

            if (!string.IsNullOrEmpty(pollErr) && string.IsNullOrEmpty(wmiError))
            {
                wmiError = pollErr;
                Emit($"[{DateTime.Now:HH:mm:ss.fff}] [WMI ERROR] {pollErr}");
            }

            IReadOnlyList<StateChange> changes = StateDiffer.Diff(previous, current);
            if (changes.Count > 0)
            {
                string ts = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
                Emit($"[{ts}] --- {changes.Count} change(s) ---");
                foreach (StateChange ch in changes)
                    Emit($"  {ch.Key,-28} : {ch.OldValue ?? "<unset>"} -> {ch.NewValue ?? "<unset>"}");
            }

            previous = current;
        }

        Emit($"Stopped at {DateTime.Now:yyyy-MM-dd HH:mm:ss}. Log saved to: {resolvedLog}");
        return 0;
    }

    private static TelemetrySnapshot Capture(
        GigabyteWmiReader wmi,
        NvmlReader? nvml,
        WindowsPowerReader powerReader,
        PassiveCoreClockReader clockReader,
        HwinfoSharedMemoryReader hwinfoReader,
        CompanionProcessDetector companionDetector,
        ThermalGuard guard)
    {
        DateTime nowUtc = DateTime.UtcNow;
        EcTelemetry ec = wmi.ReadSnapshot();
        GpuTelemetry gpu = nvml?.ReadSnapshot() ?? new GpuTelemetry { IsAvailable = false, Error = "NVML disabled (--no-nvml)" };
        PowerPlanTelemetry power = powerReader.ReadSnapshot();
        CpuClockTelemetry clocks = clockReader.ReadSnapshot();
        HwinfoTelemetry hwinfo = hwinfoReader.ReadSnapshot();
        CompanionAppsStatus apps = companionDetector.GetSnapshot(nowUtc);
        var (state, msg) = guard.Evaluate(ec, gpu);

        return new TelemetrySnapshot
        {
            TimestampUtc = nowUtc,
            TimestampLocal = nowUtc.ToLocalTime(),
            Ec = ec,
            Gpu = gpu,
            Power = power,
            CpuClocks = clocks,
            Hwinfo = hwinfo,
            CompanionApps = apps,
            GuardState = state,
            GuardMessage = msg
        };
    }

    private static void PrintSnapshotBlock(TelemetrySnapshot s, GigabyteWmiReader wmi)
    {
        Console.WriteLine($"AORUS 16X ASG -- Read-Only Snapshot ({s.TimestampLocal:yyyy-MM-dd HH:mm:ss}) | Admin={IsAdministrator()}");
        Console.WriteLine();

        Console.WriteLine("[EC / WMI GB_WMIACPI_Get]");
        if (!s.Ec.IsAvailable)
        {
            Console.WriteLine($"  Status     : Unavailable ({s.Ec.Error})");
        }
        else
        {
            string gpuText = s.Ec.GpuTempSleeping ? "Sleeping (EC=0C)" : $"{s.Ec.GpuTempC} C";
            Console.WriteLine($"  CPU / GPU  : {s.Ec.CpuTempC} C / {gpuText}");
            Console.WriteLine($"  Fans       : Fan1={s.Ec.Fan1Rpm} RPM (duty {s.Ec.CpuFanDutyRaw}/229, {s.Ec.CpuFanDutyPct}%), Fan2={s.Ec.Fan2Rpm} RPM (duty {s.Ec.GpuFanDutyRaw}/229, {s.Ec.GpuFanDutyPct}%)");
            Console.WriteLine($"  Fan Mode   : {s.Ec.InferredFanMode} (Auto={s.Ec.AutoFanStatus}, Fixed={s.Ec.FixedFanStatus}, Step={s.Ec.StepFanStatus}, NvThermalTarget={s.Ec.NvThermalTarget}, FixedSpd={s.Ec.FixedFanSpeed})");
            Console.WriteLine($"  GPU Flags  : DynBoost={s.Ec.DynamicBoostStatus}, AIBoost={s.Ec.AiBoostStatus}");
            string chargeMode = GigabyteWmiWriter.FormatChargeMode(s.Ec.ChargePolicy, s.Ec.ChargeStop);
            Console.WriteLine($"  Battery    : {chargeMode} | RSOC={s.Ec.BatteryRsoc}%, ChargeStop={s.Ec.ChargeStop}%, Policy={s.Ec.ChargePolicy}, Health={s.Ec.BatteryHealth}");

            var curve = wmi.ReadFanCurve(out string? curveErr);
            if (curve.Count > 0)
            {
                Console.WriteLine("  Fan Curve  : " + string.Join(", ", curve.Select(p => $"[{p.Index}] {p.TemperatureC}C:{p.DutyRaw}")));
            }
            else if (!string.IsNullOrEmpty(curveErr))
            {
                Console.WriteLine($"  Fan Curve  : {curveErr}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("[NVIDIA NVML]");
        if (!s.Gpu.IsAvailable)
        {
            Console.WriteLine($"  Status     : Unavailable ({s.Gpu.Error})");
        }
        else
        {
            Console.WriteLine($"  Adapter    : {s.Gpu.Name}");
            Console.WriteLine($"  Temp/Load  : {s.Gpu.TempC} C | GPU {s.Gpu.GpuUtilPct}% | Mem {s.Gpu.MemUtilPct}%");
            Console.WriteLine($"  Power/Lim  : {s.Gpu.PowerWatts:F2} W / {s.Gpu.EnforcedPowerLimitWatts:F2} W (filtered outliers: {s.Gpu.FilteredPowerOutlierCount})");
            Console.WriteLine($"  Clocks     : Core {s.Gpu.GraphicsClockMHz} MHz | Mem {s.Gpu.MemoryClockMHz} MHz | P{s.Gpu.PState}");
            Console.WriteLine($"  Throttle   : {s.Gpu.ThrottleReasonsSummary} ({s.Gpu.ThrottleReasonsHex})");
        }

        Console.WriteLine();
        Console.WriteLine("[Windows Power & Battery]");
        string acText = s.Power.OnAcPower.HasValue ? (s.Power.OnAcPower.Value ? "AC" : "Battery") : "Unknown";
        string rateText = s.Power.BatteryRateWatts.HasValue ? $"{s.Power.BatteryRateWatts:+0.00;-0.00;0.00} W" : "--";
        string drainFlag = s.Power.IsDrainingOnAc ? " [DRAINING ON AC]" : "";
        Console.WriteLine($"  Power/Batt : {acText} ({s.Power.BatteryPercent}%) | Rate={rateText}{drainFlag} | Rem={s.Power.BatteryRemainingMWh}/{s.Power.BatteryFullChargeMWh} mWh");
        Console.WriteLine($"  Plan       : {s.Power.ActivePlanName} ({s.Power.ActivePlanGuid})");
        Console.WriteLine($"  Freq Caps  : P-core={s.Power.PcoreMaxFreqMHz} MHz | E-core={s.Power.EcoreMaxFreqMHz} MHz");
        if (s.CpuClocks.IsAvailable)
            Console.WriteLine($"  LiveClocks : P max/avg={s.CpuClocks.PcoreMaxMHz}/{s.CpuClocks.PcoreAvgMHz} MHz | E max/avg={s.CpuClocks.EcoreMaxMHz}/{s.CpuClocks.EcoreAvgMHz} MHz");
        Console.WriteLine();
        Console.WriteLine("[HWiNFO64 Shared Memory]");
        if (s.Hwinfo.IsAvailable)
            Console.WriteLine($"  Pkg/CoreMax: {s.Hwinfo.CpuPackageTempC} C / {s.Hwinfo.CoreMaxTempC} C | PkgPower={s.Hwinfo.CpuPackagePowerW} W | GPU Hotspot={s.Hwinfo.GpuHotspotTempC} C | Flags={s.Hwinfo.ThrottleSummary}");
        else
            Console.WriteLine($"  Status     : {s.Hwinfo.Error}");
        Console.WriteLine();
        Console.WriteLine($"[Thermal Guard] {s.GuardState}: {s.GuardMessage}");
    }

    private static int RunGovernorLogOnly(
        int intervalMs,
        GovernorConfig config,
        string? logPath,
        string? csvPath,
        bool noNvml)
    {
        string resolvedLog = string.IsNullOrWhiteSpace(logPath)
            ? Path.Combine(AppContext.BaseDirectory, "logs", $"governor-{DateTime.Now:yyyyMMdd-HHmmss}.log")
            : logPath;

        using var wmi = new GigabyteWmiReader();
        using var nvml = noNvml ? null : new NvmlReader();
        using var clockReader = new PassiveCoreClockReader();
        using var hwinfoReader = new HwinfoSharedMemoryReader();
        var companionDetector = new CompanionProcessDetector();
        var powerReader = new WindowsPowerReader();
        var guard = new ThermalGuard();
        var gov = new TemperatureGovernor(config);
        using var govLogger = new GovernorDecisionLogger();
        using var csvLogger = new CsvTelemetryLogger();

        govLogger.Start(resolvedLog, config);
        if (!string.IsNullOrWhiteSpace(csvPath))
            csvLogger.Start(csvPath);

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        string? pendingMark = null;
        var markSync = new object();
        if (!Console.IsInputRedirected)
        {
            _ = Task.Run(() =>
            {
                while (!cts.Token.IsCancellationRequested)
                {
                    string? line = Console.ReadLine();
                    if (line == null) break;
                    string tag = string.IsNullOrWhiteSpace(line) ? "MARK" : line.Trim();
                    lock (markSync) pendingMark = tag;
                    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] === QUEUED EVENT MARK: {tag} ===");
                }
            }, cts.Token);
        }

        Console.WriteLine($"AORUS 16X ASG -- Temperature Governor [LOG-ONLY] | Admin={IsAdministrator()} | Interval={intervalMs}ms");
        Console.WriteLine($"CPU Thresholds: Warn>{config.CpuWarnC}C Clamp>{config.CpuClampC}C StepDown<{config.CpuStepDownC}C | GPU Thresholds: Warn>{config.GpuWarnC}C Clamp>{config.GpuClampC}C StepDown<{config.GpuStepDownC}C");
        Console.WriteLine($"Decision Log  : {resolvedLog}");
        if (csvLogger.IsLogging)
            Console.WriteLine($"CSV Log       : {csvLogger.FilePath} (type a tag + Enter to mark event)");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine($"Time     | Pwr  | CPU(raw/filt/slp/p{config.ProjectionHorizonSec})    | GPU(raw/filt/slp/p{config.ProjectionHorizonSec})    | Power  | Fans      | GovState    | Action / Reason");
        Console.WriteLine(new string('-', 135));

        while (!cts.Token.IsCancellationRequested)
        {
            DateTime nowUtc = DateTime.UtcNow;
            EcTelemetry ec = wmi.ReadSnapshot();
            GpuTelemetry gpu = nvml?.ReadSnapshot() ?? new GpuTelemetry { IsAvailable = false, Error = "NVML disabled" };
            PowerPlanTelemetry power = powerReader.ReadSnapshot();
            CpuClockTelemetry clocks = clockReader.ReadSnapshot();
            HwinfoTelemetry hwinfo = hwinfoReader.ReadSnapshot();
            CompanionAppsStatus apps = companionDetector.GetSnapshot(nowUtc);
            var (gState, gMsg) = guard.Evaluate(ec, gpu);
            GovernorEvaluation eval = gov.Evaluate(nowUtc, ec, gpu, power.OnAcPower, hwinfo);

            string? markNow;
            lock (markSync)
            {
                markNow = pendingMark;
                pendingMark = null;
            }

            govLogger.WriteIfRelevant(eval, ec, gpu);
            if (csvLogger.IsLogging)
            {
                csvLogger.Write(new TelemetrySnapshot
                {
                    TimestampUtc = nowUtc,
                    TimestampLocal = nowUtc.ToLocalTime(),
                    Ec = ec,
                    Gpu = gpu,
                    Power = power,
                    CpuClocks = clocks,
                    Hwinfo = hwinfo,
                    CompanionApps = apps,
                    EventMark = markNow,
                    GuardState = gState,
                    GuardMessage = gMsg,
                    Governor = eval
                });
            }

            string ts = eval.TimestampLocal.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            string pwrSrc = eval.OnAcPower.HasValue ? (eval.OnAcPower.Value ? "AC  " : "Batt") : "?   ";
            string cpuCol = FormatTrendCol(eval.Cpu);
            string gpuCol = eval.GpuAsleep ? "ASLEEP                  " : FormatTrendCol(eval.Gpu);
            string pwr = gpu.PowerWatts.HasValue ? $"{gpu.PowerWatts,5:F1}W" : "   --W";
            string fans = $"{(ec.Fan1Rpm?.ToString() ?? "--"),4}/{(ec.Fan2Rpm?.ToString() ?? "--"),4}";
            string summary = eval.IntendedAction != GovernorAction.None ? $"{eval.ActionSummary} ({eval.Reason})" : eval.Reason;

            Console.WriteLine($"{ts} | {pwrSrc} | {cpuCol,-24} | {gpuCol,-24} | {pwr} | {fans} | {eval.State,-11} | {summary}");

            if (eval.StateChanged && eval.State is GovernorState.Warning or GovernorState.Clamp or GovernorState.SensorFault)
            {
                Console.WriteLine($"[{ts}] *** {eval.ActionSummary} | {eval.Reason} ***");
                try { Console.Beep(eval.State == GovernorState.Warning ? 880 : 1200, 300); } catch { /* ignore */ }
            }

            try
            {
                Task.Delay(intervalMs, cts.Token).GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        string? savedCsv = csvLogger.FilePath;
        csvLogger.Stop();
        Console.WriteLine($"Governor stopped. Decision log saved to: {resolvedLog}");
        if (!string.IsNullOrWhiteSpace(savedCsv) && File.Exists(savedCsv))
        {
            SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(savedCsv, config);
            var (mdPath, _) = SessionAnalyzer.SaveReport(rep);
            Console.WriteLine();
            Console.WriteLine(SessionAnalyzer.FormatMarkdownReport(rep));
            Console.WriteLine($"Summary saved to: {mdPath}");
        }
        return 0;
    }

    private static int RunTestFanWatchdog(int duty)
    {
        if (duty < GigabyteWmiWriter.MinOverrideFanDuty || duty > GigabyteWmiWriter.MaxOverrideFanDuty)
        {
            Console.Error.WriteLine($"Invalid fan duty {duty}. Must be between {GigabyteWmiWriter.MinOverrideFanDuty} and {GigabyteWmiWriter.MaxOverrideFanDuty}.");
            return 2;
        }

        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Access denied -- run --test-fan-watchdog from an Administrator PowerShell.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        if (watchdogExe == null)
        {
            Console.Error.WriteLine("Could not locate aorus-watchdog.exe. Build the solution first.");
            return 1;
        }

        using var reader = new GigabyteWmiReader();
        using var writer = new GigabyteWmiWriter();

        EcTelemetry baseline = reader.ReadSnapshot();
        if (!baseline.IsAvailable)
        {
            Console.Error.WriteLine($"Unable to read baseline EC state: {baseline.Error}");
            return 1;
        }

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(logsDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(logsDir, $"watchdog-hb-{pid}.txt");
        string wdLogPath = Path.Combine(logsDir, $"watchdog-{DateTime.Now:yyyyMMdd-HHmmss}.log");

        var state = new WatchdogState
        {
            ParentPid = pid,
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            BaselineFixedFanStatus = baseline.FixedFanStatus ?? 0,
            BaselineAutoFanStatus = baseline.AutoFanStatus ?? 0,
            BaselineStepFanStatus = baseline.StepFanStatus ?? 0,
            BaselineNvThermalTarget = baseline.NvThermalTarget ?? 0
        };
        WatchdogProtocol.SaveState(statePath, state);
        WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);

        using Process? wdProc = Process.Start(new ProcessStartInfo(watchdogExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{statePath}\" --heartbeat \"{hbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });

        if (wdProc == null)
        {
            Console.Error.WriteLine("Failed to launch aorus-watchdog.exe.");
            return 1;
        }

        Thread.Sleep(300);
        if (wdProc.HasExited)
        {
            Console.Error.WriteLine($"Watchdog exited prematurely (ExitCode={wdProc.ExitCode}) before setting fans. See: {wdLogPath}");
            return 1;
        }

        Console.WriteLine($"Baseline  : FixedFan={baseline.FixedFanStatus}, FixedSpeed={baseline.FixedFanSpeed}, CpuDuty={baseline.CpuFanDutyRaw}, GpuDuty={baseline.GpuFanDutyRaw}, RPM={baseline.Fan1Rpm}/{baseline.Fan2Rpm}");
        Console.WriteLine($"Watchdog  : Started PID={wdProc.Id} ({watchdogExe})");
        Console.WriteLine($"ParentPID : {pid}  <-- Force-kill with: Stop-Process -Id {pid} -Force");
        Console.WriteLine($"WD Log    : {wdLogPath}");

        FanWriteResult setRes = writer.SetFixedFans(duty, reader);
        Console.WriteLine($"SetFans   : {setRes.Message}");
        if (!setRes.Success || !setRes.Verified)
        {
            writer.ReleaseFixedFans(reader);
            WatchdogProtocol.SaveState(statePath, state with { CleanExit = true });
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        Console.WriteLine("Heartbeat running (500ms). Press Ctrl+C for clean restore, or kill this PID to test watchdog.");
        int tick = 0;
        while (!cts.Token.IsCancellationRequested)
        {
            if (wdProc.HasExited)
            {
                Console.Error.WriteLine($"ALERT: Watchdog exited unexpectedly (ExitCode={wdProc.ExitCode})! Releasing fixed fans immediately. See: {wdLogPath}");
                FanWriteResult emergencyRel = writer.ReleaseFixedFans(reader);
                Console.WriteLine($"Emergency Release: {emergencyRel.Message}");
                WatchdogProtocol.SaveState(statePath, state with { CleanExit = true });
                return 1;
            }

            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            if (tick % 2 == 0)
            {
                EcTelemetry snap = reader.ReadSnapshot();
                Console.WriteLine($"  [{DateTime.Now:HH:mm:ss}] FixedFan={snap.FixedFanStatus} CpuDuty={snap.CpuFanDutyRaw} GpuDuty={snap.GpuFanDutyRaw} RPM={snap.Fan1Rpm}/{snap.Fan2Rpm}");
            }
            tick++;
            try { Task.Delay(500, cts.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { break; }
        }

        Console.WriteLine("Ctrl+C received -- releasing fixed fans cleanly...");
        FanWriteResult relRes = writer.ReleaseFixedFans(reader);
        Console.WriteLine($"Release   : {relRes.Message}");
        WatchdogProtocol.SaveState(statePath, state with { CleanExit = true });
        Thread.Sleep(3000);
        EcTelemetry after = reader.ReadSnapshot();
        Console.WriteLine($"After +3s : FixedFan={after.FixedFanStatus}, CpuDuty={after.CpuFanDutyRaw}, GpuDuty={after.GpuFanDutyRaw}, RPM={after.Fan1Rpm}/{after.Fan2Rpm}");
        return (relRes.Success && relRes.Verified) ? 0 : 1;
    }

    private static string? ResolveWatchdogExePath()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "aorus-watchdog.exe");
        if (File.Exists(local))
            return local;

        foreach (string cfg in new[] { "Release", "Debug" })
        {
            string sibling = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "AorusControl.Watchdog", "bin", cfg, "net8.0-windows", "aorus-watchdog.exe"));
            if (File.Exists(sibling))
                return sibling;
        }

        return null;
    }

    private static int RunVerifyCpuCaps()
    {
        if (Process.GetProcessesByName("AutoPowerPlan").Length > 0)
        {
            Console.Error.WriteLine("AutoPowerPlan.exe is currently running and would override power plans. Stop it first (Stop-Process -Name AutoPowerPlan -Force), then re-run --verify-cpu-caps.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        if (watchdogExe == null)
        {
            Console.Error.WriteLine("Could not locate aorus-watchdog.exe. Build the solution first.");
            return 1;
        }

        CpuCapConfig capCfg = AppSettingsStore.Load();
        var powerCtrl = new WindowsPowerController();
        bool onAc = powerCtrl.IsOnAcPower() ?? true;
        PlanEnsureResult ensure = powerCtrl.EnsureAndActivateAorusPlan(capCfg.BasePlanName);
        if (!ensure.Success)
        {
            Console.Error.WriteLine($"Failed to prepare AorusControl power plan: {ensure.Message}");
            return 1;
        }

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(logsDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(logsDir, $"watchdog-hb-{pid}.txt");
        string wdLogPath = Path.Combine(logsDir, $"watchdog-cpu-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        string reportPath = Path.Combine(logsDir, "3b-cpu-verify.json");

        var wdState = new WatchdogState
        {
            ParentPid = pid,
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            OriginalPowerPlanGuid = ensure.OriginalPlanGuid.ToString()
        };
        WatchdogProtocol.SaveState(statePath, wdState);
        WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);

        using Process? wdProc = Process.Start(new ProcessStartInfo(watchdogExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{statePath}\" --heartbeat \"{hbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (wdProc == null)
        {
            WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out _);
            Console.Error.WriteLine("Failed to start aorus-watchdog.exe.");
            return 1;
        }

        Thread.Sleep(300);
        if (wdProc.HasExited)
        {
            WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out _);
            Console.Error.WriteLine($"Watchdog exited prematurely (ExitCode={wdProc.ExitCode}). See: {wdLogPath}");
            return 1;
        }

        try
        {
            Console.WriteLine($"Original  : '{ensure.OriginalPlanName}' ({ensure.OriginalPlanGuid}) | PowerSource={(onAc ? "AC" : "Battery")}");
            Console.WriteLine($"Managed   : {ensure.Message}");
            Console.WriteLine($"Watchdog  : PID={wdProc.Id} ({wdLogPath})");

            // Test A: PROCFREQMAX=1800, PROCFREQMAX1=0
            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            CpuCapApplyResult resA = powerCtrl.ApplyFrequencyCaps(ensure.ManagedPlanGuid, onAc, new CpuFreqCapProfile(1800, 0));
            Console.WriteLine($"\n[Test A] {resA.Message}");
            CoreClockSampleReport aP = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.PcoreAffinityMask, 1500);
            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            CoreClockSampleReport aE = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.EcoreAffinityMask, 1500);
            Console.WriteLine($"  Pinned P-cores (0xFFFF, 0-15)   : P-peak={aP.PcorePeakMHz} MHz (avg {aP.PcoreAvgActiveMHz}), E-peak={aP.EcorePeakMHz} MHz");
            Console.WriteLine($"  Pinned E-cores (0xFF0000, 16-23): P-peak={aE.PcorePeakMHz} MHz, E-peak={aE.EcorePeakMHz} MHz (avg {aE.EcoreAvgActiveMHz})");

            // Test B: PROCFREQMAX=0, PROCFREQMAX1=1800
            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            CpuCapApplyResult resB = powerCtrl.ApplyFrequencyCaps(ensure.ManagedPlanGuid, onAc, new CpuFreqCapProfile(0, 1800));
            Console.WriteLine($"\n[Test B] {resB.Message}");
            CoreClockSampleReport bP = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.PcoreAffinityMask, 1500);
            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            CoreClockSampleReport bE = PerCoreClockProbe.RunPinnedProbe(PerCoreClockProbe.EcoreAffinityMask, 1500);
            Console.WriteLine($"  Pinned P-cores (0xFFFF, 0-15)   : P-peak={bP.PcorePeakMHz} MHz (avg {bP.PcoreAvgActiveMHz}), E-peak={bP.EcorePeakMHz} MHz");
            Console.WriteLine($"  Pinned E-cores (0xFF0000, 16-23): P-peak={bE.PcorePeakMHz} MHz, E-peak={bE.EcorePeakMHz} MHz (avg {bE.EcoreAvgActiveMHz})");

            // Test C: Configured defaults (AC 2800/3600, Battery 2200/2800)
            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            var cfg = new CpuCapConfig();
            var (acRes, dcRes) = powerCtrl.ApplyProfileBothSources(ensure.ManagedPlanGuid, cfg.AcProfile, cfg.BatteryProfile);
            Console.WriteLine($"\n[Test C] Configured Defaults");
            Console.WriteLine($"  {acRes.Message}");
            Console.WriteLine($"  {dcRes.Message}");

            var report = new
            {
                TimestampLocal = DateTime.Now,
                PowerSource = onAc ? "AC" : "Battery",
                OriginalPlan = new { Guid = ensure.OriginalPlanGuid, Name = ensure.OriginalPlanName },
                ManagedPlanGuid = ensure.ManagedPlanGuid,
                TestA_FreqMax1800_FreqMax1Uncapped = new
                {
                    Apply = resA,
                    PinnedPcore_0xFFFF = new { aP.PcorePeakMHz, aP.PcoreAvgActiveMHz, aP.EcorePeakMHz },
                    PinnedEcore_0xFF0000 = new { aE.PcorePeakMHz, aE.EcorePeakMHz, aE.EcoreAvgActiveMHz }
                },
                TestB_FreqMaxUncapped_FreqMax1_1800 = new
                {
                    Apply = resB,
                    PinnedPcore_0xFFFF = new { bP.PcorePeakMHz, bP.PcoreAvgActiveMHz, bP.EcorePeakMHz },
                    PinnedEcore_0xFF0000 = new { bE.PcorePeakMHz, bE.EcorePeakMHz, bE.EcoreAvgActiveMHz }
                },
                TestC_ConfiguredDefaults = new { Ac = acRes, Dc = dcRes }
            };
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            Console.WriteLine($"\nSaved 3b report to: {reportPath}");
            return (resA.Verified && resB.Verified && acRes.Verified && dcRes.Verified) ? 0 : 1;
        }
        finally
        {
            bool restored = WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out string restoreMsg);
            Console.WriteLine($"Restore   : {restoreMsg}");
            WatchdogProtocol.SaveState(statePath, wdState with { CleanExit = true });
            if (!restored) Environment.ExitCode = 1;
        }
    }

    private static int RunTestPowerWatchdog()
    {
        if (Process.GetProcessesByName("AutoPowerPlan").Length > 0)
        {
            Console.Error.WriteLine("AutoPowerPlan.exe is running and would compete for the active plan. Stop it first.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        if (watchdogExe == null)
        {
            Console.Error.WriteLine("Could not locate aorus-watchdog.exe. Build the solution first.");
            return 1;
        }

        CpuCapConfig cfg = AppSettingsStore.Load();
        var powerCtrl = new WindowsPowerController();
        PlanEnsureResult ensure = powerCtrl.EnsureAndActivateAorusPlan(cfg.BasePlanName);
        if (!ensure.Success)
        {
            Console.Error.WriteLine($"Failed to activate AorusControl plan: {ensure.Message}");
            return 1;
        }

        bool onAc = powerCtrl.IsOnAcPower() ?? true;
        var (acRes, dcRes) = powerCtrl.ApplyProfileBothSources(ensure.ManagedPlanGuid, cfg.AcProfile, cfg.BatteryProfile);

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(logsDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(logsDir, $"watchdog-hb-{pid}.txt");
        string wdLogPath = Path.Combine(logsDir, $"watchdog-pwr-{DateTime.Now:yyyyMMdd-HHmmss}.log");

        var wdState = new WatchdogState
        {
            ParentPid = pid,
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            OriginalPowerPlanGuid = ensure.OriginalPlanGuid.ToString()
        };
        WatchdogProtocol.SaveState(statePath, wdState);
        WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);

        using Process? wdProc = Process.Start(new ProcessStartInfo(watchdogExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{statePath}\" --heartbeat \"{hbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (wdProc == null)
        {
            WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out _);
            Console.Error.WriteLine("Failed to launch aorus-watchdog.exe.");
            return 1;
        }

        Thread.Sleep(300);
        if (wdProc.HasExited)
        {
            WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out _);
            Console.Error.WriteLine($"Watchdog exited prematurely (ExitCode={wdProc.ExitCode}). See: {wdLogPath}");
            return 1;
        }

        Console.WriteLine($"Original  : '{ensure.OriginalPlanName}' ({ensure.OriginalPlanGuid})");
        Console.WriteLine($"Managed   : {ensure.Message}");
        Console.WriteLine($"AC Caps   : {acRes.Message}");
        Console.WriteLine($"DC Caps   : {dcRes.Message}");
        Console.WriteLine($"Watchdog  : Started PID={wdProc.Id}");
        Console.WriteLine($"ParentPID : {pid}  <-- Force-kill with: Stop-Process -Id {pid} -Force");
        Console.WriteLine($"WD Log    : {wdLogPath}");

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        bool prevAc = onAc;
        int tick = 0;
        while (!cts.Token.IsCancellationRequested)
        {
            if (wdProc.HasExited)
            {
                Console.Error.WriteLine($"ALERT: Watchdog exited unexpectedly (ExitCode={wdProc.ExitCode})! Restoring original plan.");
                WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out string m);
                Console.WriteLine($"Emergency Restore: {m}");
                WatchdogProtocol.SaveState(statePath, wdState with { CleanExit = true });
                return 1;
            }

            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            if (tick % 2 == 0)
            {
                bool curAc = powerCtrl.IsOnAcPower() ?? prevAc;
                if (curAc != prevAc)
                {
                    prevAc = curAc;
                    CpuFreqCapProfile eff = WindowsPowerController.ComputeEffectiveCaps(cfg, curAc, governorClampActive: false);
                    CpuCapApplyResult sw = powerCtrl.ApplyFrequencyCaps(ensure.ManagedPlanGuid, curAc, eff);
                    Console.WriteLine($"  [{DateTime.Now:HH:mm:ss}] Power source changed -> {(curAc ? "AC" : "Battery")}: {sw.Message}");
                }

                if (powerCtrl.CheckExternalPlanChange(ensure.ManagedPlanGuid, out Guid extGuid, out string extName))
                {
                    Console.WriteLine($"  [{DateTime.Now:HH:mm:ss}] WARNING: Active plan changed externally to '{extName}' ({extGuid})");
                }
            }

            tick++;
            try { Task.Delay(500, cts.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { break; }
        }

        bool restored = WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out string restoreMsg);
        Console.WriteLine($"Restore   : {restoreMsg}");
        WatchdogProtocol.SaveState(statePath, wdState with { CleanExit = true });
        return restored ? 0 : 1;
    }

    private static int RunReclonePlan(string? basePlanOverride)
    {
        if (Process.GetProcessesByName("AutoPowerPlan").Length > 0)
        {
            Console.Error.WriteLine("AutoPowerPlan.exe is running and would override power plans. Stop it first.");
            return 1;
        }

        CpuCapConfig cfg = AppSettingsStore.Load();
        string requestedBase = string.IsNullOrWhiteSpace(basePlanOverride) ? cfg.BasePlanName : basePlanOverride.Trim();
        if (!string.IsNullOrWhiteSpace(basePlanOverride))
        {
            cfg = cfg with { BasePlanName = requestedBase };
            AppSettingsStore.Save(cfg);
        }

        var powerCtrl = new WindowsPowerController();
        PlanEnsureResult ensure = powerCtrl.EnsureAndActivateAorusPlan(requestedBase, forceReclone: true);
        if (!ensure.Success)
        {
            Console.Error.WriteLine($"Re-clone failed: {ensure.Message}");
            return 1;
        }

        try
        {
            var (acRes, dcRes) = powerCtrl.ApplyProfileBothSources(ensure.ManagedPlanGuid, cfg.AcProfile, cfg.BatteryProfile);
            IReadOnlyList<PowerSettingDiff> diffs = WindowsPowerController.DiffNonFrequencySettings(ensure.BasePlanGuid, ensure.ManagedPlanGuid, out string? diffErr);

            Console.WriteLine($"Original  : '{ensure.OriginalPlanName}' ({ensure.OriginalPlanGuid})");
            Console.WriteLine($"Base Plan : '{ensure.BasePlanName}' ({ensure.BasePlanGuid})");
            Console.WriteLine($"Managed   : {ensure.Message}");
            Console.WriteLine($"AC Caps   : {acRes.Message}");
            Console.WriteLine($"DC Caps   : {dcRes.Message}");
            if (diffErr != null)
            {
                Console.Error.WriteLine($"Diff Error: {diffErr}");
            }
            else if (diffs.Count == 0)
            {
                Console.WriteLine($"Non-Freq Diffs: 0 differences vs '{ensure.BasePlanName}'");
            }
            else
            {
                Console.WriteLine($"Non-Freq Diffs ({diffs.Count}) vs '{ensure.BasePlanName}':");
                foreach (PowerSettingDiff d in diffs)
                    Console.WriteLine($"  [{d.PowerSource}] {d.SubgroupName} -> {d.SettingName} ({d.SettingGuid}): Base={d.BaseValueHex} vs Clone={d.CloneValueHex}");
            }

            string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            string reportPath = Path.Combine(logsDir, "3b-reclone-diff.json");
            var report = new
            {
                TimestampLocal = DateTime.Now,
                OriginalPlan = new { Guid = ensure.OriginalPlanGuid, Name = ensure.OriginalPlanName },
                BasePlan = new { Guid = ensure.BasePlanGuid, Name = ensure.BasePlanName },
                ManagedPlanGuid = ensure.ManagedPlanGuid,
                CreatedNew = ensure.CreatedNew,
                AcCaps = acRes,
                DcCaps = dcRes,
                DiffError = diffErr,
                NonFrequencyDiffCount = diffs.Count,
                NonFrequencyDiffs = diffs
            };
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            Console.WriteLine($"Saved diff report to: {reportPath}");
            return acRes.Verified && dcRes.Verified && diffErr == null ? 0 : 1;
        }
        finally
        {
            bool restored = WindowsPowerController.RestorePlan(ensure.OriginalPlanGuid, out string restoreMsg);
            Console.WriteLine($"Restore   : {restoreMsg}");
            if (!restored) Environment.ExitCode = 1;
        }
    }

    private static int RunVerifyGpuLock(int maxClockMHz)
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Administrator rights required for --lock-gpu-clocks / --reset-gpu-clocks.");
            return 1;
        }

        SupportedClocksInfo supported = GpuClockController.QuerySupportedClocks();
        Console.WriteLine(supported.Success
            ? $"Supported : {supported.MinGraphicsMHz}..{supported.MaxGraphicsMHz} MHz ({supported.GraphicsClockCount} steps, mem tiers: {string.Join("/", supported.MemoryTiersMHz)})"
            : $"Supported : Error: {supported.Error}");

        GpuClockStatus baseline = GpuClockController.ReadClockStatus();
        IReadOnlyList<string> procsBefore = GpuClockController.QueryGpuProcesses();
        Console.WriteLine($"Baseline  : SM={baseline.CurrentSmMHz} MHz Mem={baseline.CurrentMemoryMHz} MHz MaxSM={baseline.MaxSmMHz} MHz P={baseline.PState} Temp={baseline.TempC}C Power={baseline.PowerWatts}W Limit={baseline.PowerLimitW?.ToString("F1") ?? "[N/A]"}W Enforced={baseline.EnforcedPowerLimitW}W AppClocksActive={baseline.AppClocksSettingActive}");
        Console.WriteLine($"GPU Procs : {(procsBefore.Count == 0 ? "none" : string.Join("; ", procsBefore))}");

        string markerPath = GpuClockController.GetDefaultMarkerPath();
        GpuClockActionResult lockRes = GpuClockController.LockGpuClocks(GpuClockController.MinSupportedClockMHz, maxClockMHz, markerPath);
        Console.WriteLine($"Lock      : {lockRes.Message}");
        if (!lockRes.Success)
        {
            _ = GpuClockController.ResetGpuClocks(markerPath);
            return 1;
        }

        try
        {
            GpuProbeReport lockedProbe = CudaLightProbe.RunLightActivityAndSample(3500, maxSafeTempC: 65);
            Console.WriteLine($"Probe(Lock): Success={lockedProbe.Success} Samples={lockedProbe.SampleCount} SM={lockedProbe.MinSmMHz}..{lockedProbe.MaxSmMHz} MHz (avg {lockedProbe.AvgSmMHz}) PeakTemp={lockedProbe.PeakTempC}C PeakPower={lockedProbe.PeakPowerW}W Util={lockedProbe.PeakGpuUtilPct}% Aborted={lockedProbe.AbortedForTemp}");

            GpuClockActionResult resetRes = GpuClockController.ResetGpuClocks(markerPath);
            Console.WriteLine($"Reset     : {resetRes.Message}");
            if (!resetRes.Success || lockedProbe.AbortedForTemp || !lockedProbe.MaxSmMHz.HasValue || lockedProbe.MaxSmMHz.Value > maxClockMHz + 15)
            {
                Console.Error.WriteLine("Safety/verification failure during locked probe or reset; aborting remaining probe.");
                return 1;
            }

            GpuProbeReport resetProbe = CudaLightProbe.RunLightActivityAndSample(3500, maxSafeTempC: 65);
            Console.WriteLine($"Probe(Free): Success={resetProbe.Success} Samples={resetProbe.SampleCount} SM={resetProbe.MinSmMHz}..{resetProbe.MaxSmMHz} MHz (avg {resetProbe.AvgSmMHz}) PeakTemp={resetProbe.PeakTempC}C PeakPower={resetProbe.PeakPowerW}W Util={resetProbe.PeakGpuUtilPct}% Aborted={resetProbe.AbortedForTemp}");

            Thread.Sleep(2000);
            GpuClockStatus finalStatus = GpuClockController.ReadClockStatus();
            IReadOnlyList<string> procsAfter = GpuClockController.QueryGpuProcesses();
            Console.WriteLine($"AfterReset: SM={finalStatus.CurrentSmMHz} MHz Mem={finalStatus.CurrentMemoryMHz} MHz MaxSM={finalStatus.MaxSmMHz} MHz P={finalStatus.PState} Temp={finalStatus.TempC}C Power={finalStatus.PowerWatts}W Limit={finalStatus.PowerLimitW?.ToString("F1") ?? "[N/A]"}W Enforced={finalStatus.EnforcedPowerLimitW}W AppClocksActive={finalStatus.AppClocksSettingActive}");

            string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            string reportPath = Path.Combine(logsDir, "3c-gpu-verify.json");
            var report = new
            {
                TimestampLocal = DateTime.Now,
                SupportedClocks = supported,
                Baseline = baseline,
                ProcessesBefore = procsBefore,
                LockResult = lockRes,
                LockedProbe = lockedProbe,
                ResetResult = resetRes,
                UnlockedProbe = resetProbe,
                AfterReset = finalStatus,
                ProcessesAfter = procsAfter
            };
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            Console.WriteLine($"Saved 3c report to: {reportPath}");

            bool lockCappedOk = lockedProbe.Success && !lockedProbe.AbortedForTemp && lockedProbe.MaxSmMHz.HasValue && lockedProbe.MaxSmMHz.Value <= maxClockMHz + 15;
            bool unlockedRestoredOk = resetRes.Success && resetProbe.Success && !resetProbe.AbortedForTemp && resetProbe.MaxSmMHz.HasValue && resetProbe.MaxSmMHz.Value > maxClockMHz;
            return (lockCappedOk && unlockedRestoredOk) ? 0 : 1;
        }
        finally
        {
            if (File.Exists(markerPath))
                _ = GpuClockController.ResetGpuClocks(markerPath);
        }
    }

    private static int RunTestGpuWatchdog(int maxClockMHz)
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Administrator rights required.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        if (watchdogExe == null)
        {
            Console.Error.WriteLine("Could not locate aorus-watchdog.exe. Build the solution first.");
            return 1;
        }

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(logsDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(logsDir, $"watchdog-hb-{pid}.txt");
        string wdLogPath = Path.Combine(logsDir, $"watchdog-gpu-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        string markerPath = GpuClockController.GetDefaultMarkerPath();

        var wdState = new WatchdogState
        {
            ParentPid = pid,
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            GpuClocksLocked = true
        };
        WatchdogProtocol.SaveState(statePath, wdState);
        WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);

        using Process? wdProc = Process.Start(new ProcessStartInfo(watchdogExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{statePath}\" --heartbeat \"{hbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (wdProc == null)
        {
            Console.Error.WriteLine("Failed to launch aorus-watchdog.exe.");
            return 1;
        }

        Thread.Sleep(300);
        if (wdProc.HasExited)
        {
            Console.Error.WriteLine($"Watchdog exited prematurely (ExitCode={wdProc.ExitCode}). See: {wdLogPath}");
            return 1;
        }

        GpuClockActionResult lockRes = GpuClockController.LockGpuClocks(GpuClockController.MinSupportedClockMHz, maxClockMHz, markerPath);
        Console.WriteLine($"Watchdog  : Started PID={wdProc.Id}");
        Console.WriteLine($"ParentPID : {pid}  <-- Force-kill with: Stop-Process -Id {pid} -Force");
        Console.WriteLine($"WD Log    : {wdLogPath}");
        Console.WriteLine($"GPU Lock  : {lockRes.Message}");
        if (!lockRes.Success)
        {
            WatchdogProtocol.SaveState(statePath, wdState with { CleanExit = true, GpuClocksLocked = false });
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        while (!cts.Token.IsCancellationRequested)
        {
            if (wdProc.HasExited)
            {
                Console.Error.WriteLine($"ALERT: Watchdog exited unexpectedly (ExitCode={wdProc.ExitCode})! Resetting GPU clocks.");
                _ = GpuClockController.ResetGpuClocks(markerPath);
                WatchdogProtocol.SaveState(statePath, wdState with { CleanExit = true, GpuClocksLocked = false });
                return 1;
            }

            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            try { Task.Delay(500, cts.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { break; }
        }

        GpuClockActionResult reset = GpuClockController.ResetGpuClocks(markerPath);
        Console.WriteLine($"Reset     : {reset.Message}");
        WatchdogProtocol.SaveState(statePath, wdState with { CleanExit = true, GpuClocksLocked = false });
        return reset.Success ? 0 : 1;
    }

    private static int RunTestGpuPowerLimit(int watts)
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Administrator rights required.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        GpuClockStatus before = GpuClockController.ReadClockStatus();
        int? recordedOrig = before.PowerLimitW.HasValue
            ? (int)Math.Round(before.PowerLimitW.Value)
            : (before.EnforcedPowerLimitW.HasValue ? (int)Math.Round(before.EnforcedPowerLimitW.Value) : null);

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(logsDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(logsDir, $"watchdog-hb-{pid}.txt");
        string wdLogPath = Path.Combine(logsDir, $"watchdog-pl-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        string markerPath = GpuClockController.GetDefaultMarkerPath();

        var wdState = new WatchdogState
        {
            ParentPid = pid,
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            OriginalGpuPowerLimitWatts = recordedOrig
        };

        using Process? wdProc = watchdogExe != null
            ? StartWatchdogHelper(watchdogExe, pid, statePath, hbPath, wdLogPath, wdState)
            : null;

        try
        {
            var (supported, code, output, origW, b, a, restoreMsg) = GpuClockController.TestPowerLimitWrite(watts, markerPath);
            Console.WriteLine($"Before    : PowerLimit={b.PowerLimitW?.ToString("F1") ?? "[N/A]"}W Enforced={b.EnforcedPowerLimitW}W (recorded orig={origW}W)");
            Console.WriteLine($"nvidia-smi -pl {watts}: Supported={supported}, ExitCode={code}, Output={output}");
            if (restoreMsg != null)
                Console.WriteLine($"Restore   : {restoreMsg}");
            Console.WriteLine($"After     : PowerLimit={a.PowerLimitW?.ToString("F1") ?? "[N/A]"}W Enforced={a.EnforcedPowerLimitW}W");

            string reportPath = Path.Combine(logsDir, "3c-power-limit.json");
            var report = new
            {
                TimestampLocal = DateTime.Now,
                RequestedWatts = watts,
                RecordedOriginalWatts = origW,
                Supported = supported,
                ExitCode = code,
                Output = output,
                RestoreMessage = restoreMsg,
                Before = b,
                After = a
            };
            File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            Console.WriteLine($"Saved -pl report to: {reportPath}");
            return 0;
        }
        finally
        {
            if (wdProc != null)
            {
                WatchdogProtocol.SaveState(statePath, wdState with { CleanExit = true, OriginalGpuPowerLimitWatts = null });
            }
        }
    }

    private static Process? StartWatchdogHelper(string watchdogExe, int pid, string statePath, string hbPath, string wdLogPath, WatchdogState state)
    {
        WatchdogProtocol.SaveState(statePath, state);
        WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
        Process? proc = Process.Start(new ProcessStartInfo(watchdogExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{statePath}\" --heartbeat \"{hbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        Thread.Sleep(250);
        return proc;
    }

    private static int RunCheckStaleGpuLock()
    {
        bool recovered = GpuClockController.TryRecoverStaleLockOnStartup(GpuClockController.GetDefaultMarkerPath(), out string msg);
        Console.WriteLine($"Recovered : {recovered} | {msg}");
        return 0;
    }

    private static int RunSampleCpuTemp(int sampleCount, bool noNvml)
    {
        using var wmi = new GigabyteWmiReader();
        using var nvml = noNvml ? null : new NvmlReader();
        var powerReader = new WindowsPowerReader();
        var samples = new List<object>(sampleCount);
        var cpuTemps = new List<int>(sampleCount);

        Console.WriteLine($"Read-only idle sampling ({sampleCount} samples @ 1s)...");
        for (int i = 0; i < sampleCount; i++)
        {
            DateTime ts = DateTime.Now;
            EcTelemetry ec = wmi.ReadSnapshot();
            GpuTelemetry gpu = nvml?.ReadSnapshot() ?? new GpuTelemetry { IsAvailable = false, Error = "NVML disabled" };
            PowerPlanTelemetry power = powerReader.ReadSnapshot();
            string src = power.OnAcPower.HasValue ? (power.OnAcPower.Value ? "AC" : "Battery") : "Unknown";

            if (ec.CpuTempC.HasValue)
                cpuTemps.Add(ec.CpuTempC.Value);

            string ecGpuStr = ec.GpuTempSleeping ? "Sleeping(0)" : (ec.GpuTempC?.ToString() ?? "--");
            string nvGpuStr = gpu.IsAvailable ? $"{gpu.TempC?.ToString() ?? "--"}C {gpu.PowerWatts?.ToString("F1") ?? "--"}W" : "Unavailable";
            Console.WriteLine($"[{ts:HH:mm:ss}] getCpuTemp={ec.CpuTempC?.ToString() ?? "--"}C | getGpuTemp1={ecGpuStr} | NVML={nvGpuStr} | Fans={ec.Fan1Rpm}/{ec.Fan2Rpm} | Pwr={src}");

            samples.Add(new
            {
                TimestampLocal = ts,
                PowerSource = src,
                EcAvailable = ec.IsAvailable,
                GetCpuTempC = ec.CpuTempC,
                GetGpuTemp1C = ec.GpuTempC,
                GpuTempSleeping = ec.GpuTempSleeping,
                NvmlTempC = gpu.TempC,
                NvmlPowerW = gpu.PowerWatts,
                RejectedPowerW = gpu.RejectedPowerWatts,
                Fan1Rpm = ec.Fan1Rpm,
                Fan2Rpm = ec.Fan2Rpm
            });

            if (i + 1 < sampleCount)
                Thread.Sleep(1000);
        }

        int? minC = cpuTemps.Count > 0 ? cpuTemps.Min() : null;
        int? maxC = cpuTemps.Count > 0 ? cpuTemps.Max() : null;
        double? avgC = cpuTemps.Count > 0 ? Math.Round(cpuTemps.Average(), 1) : null;
        Console.WriteLine($"Summary   : getCpuTemp min={minC}C avg={avgC}C max={maxC}C (n={cpuTemps.Count})");

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        string reportPath = Path.Combine(logsDir, "3d-idle-cpu-sample.json");
        var report = new
        {
            TimestampLocal = DateTime.Now,
            SampleCount = sampleCount,
            MinCpuTempC = minC,
            AvgCpuTempC = avgC,
            MaxCpuTempC = maxC,
            Samples = samples
        };
        File.WriteAllText(reportPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Console.WriteLine($"Saved 3d sample to: {reportPath}");
        return cpuTemps.Count > 0 ? 0 : 1;
    }

    private static int RunCheckCrash()
    {
        string appLogs = Path.Combine(AppContext.BaseDirectory, "logs");
        UncleanShutdownReport rep = CrashRecoveryInspector.CheckForUncleanShutdown(appLogs, tailRows: 5);
        Console.WriteLine($"Detected  : {rep.Detected}");
        Console.WriteLine($"Headline  : {rep.Headline}");
        foreach (string row in rep.LastRowSummaries)
            Console.WriteLine($"  {row}");
        return 0;
    }

    private static int RunListHwinfoTemps()
    {
        using var hw = new HwinfoSharedMemoryReader();
        IReadOnlyList<HwinfoRawReading> temps = hw.ReadAllTemperatureReadings(out string? err);
        if (!string.IsNullOrEmpty(err))
        {
            Console.WriteLine($"HWiNFO SHM unavailable: {err}");
            return 1;
        }

        HwinfoTelemetry matched = HwinfoSharedMemoryReader.MatchReadings(temps);
        Console.WriteLine($"Exposed HWiNFO Temperature Sensors ({temps.Count} total; {matched.AuxTempsC.Count} captured in hwinfo_aux_temps):");
        foreach (HwinfoRawReading r in temps)
        {
            bool excluded = HwinfoSharedMemoryReader.IsExcludedPrimaryOrPerCoreTemp(r.Label);
            string bucket = excluded ? "primary/per-core" : $"aux -> {HwinfoSharedMemoryReader.BuildAuxTempKey(r.SensorName, r.Label)}";
            Console.WriteLine($"  [{r.SensorName}] {r.Label} = {r.Value:F1} {r.Unit}  ({bucket})");
        }
        return 0;
    }

    private static int RunAnalyzeSession(string csvPath, string? hwinfoCsv, bool replayGovernor)
    {
        SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(csvPath, new GovernorConfig(), hwinfoCsv, replayGovernor);
        var (mdPath, jsonPath) = SessionAnalyzer.SaveReport(rep);
        Console.WriteLine(SessionAnalyzer.FormatMarkdownReport(rep));
        Console.WriteLine($"Saved Markdown summary: {mdPath}");
        Console.WriteLine($"Saved JSON summary    : {jsonPath}");
        return 0;
    }

    private static string FormatTrendCol(ChannelTrend t)
    {
        string r = t.RawTempC?.ToString(CultureInfo.InvariantCulture) ?? "--";
        string f = t.FilteredTempC.HasValue ? t.FilteredTempC.Value.ToString("F0", CultureInfo.InvariantCulture) : "--";
        string s = t.SlopeCPerSec.HasValue ? t.SlopeCPerSec.Value.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) : " -- ";
        string p = t.ProjectedTempC.HasValue ? t.ProjectedTempC.Value.ToString("F0", CultureInfo.InvariantCulture) : "--";
        return $"{r,2}/{f,2}/{s,4}/{p,3}";
    }

    private static void PrintHelp()
    {
        Console.WriteLine("aorusctl -- AORUS 16X ASG Monitor, Governor [Log-Only], Battery, Fan & CPU Plan Control (Stage 3b)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  aorusctl --once [--no-nvml]");
        Console.WriteLine("  aorusctl --cli [--interval <ms>] [--cpu-cutoff <C>] [--gpu-cutoff <C>] [--log <path>] [--no-nvml]");
        Console.WriteLine("  aorusctl --diff [--interval <ms>] [--log <path>] [--no-nvml]");
        Console.WriteLine("  aorusctl --governor [--interval <ms>] [--cpu-warn <C>] [--cpu-clamp <C>] [--cpu-stepdown <C>] [--gpu-warn <C>] [--gpu-clamp <C>] [--gpu-stepdown <C>] [--log <path>] [--csv <path>] [--no-nvml]");
        Console.WriteLine("  aorusctl --test-fan-watchdog [--duty <57..229>]");
        Console.WriteLine("  aorusctl --verify-cpu-caps");
        Console.WriteLine("  aorusctl --test-power-watchdog");
        Console.WriteLine("  aorusctl --reclone-plan [--base-plan \"<name>\"]");
        Console.WriteLine("  aorusctl --verify-gpu-lock [--max-clock <210..600>]");
        Console.WriteLine("  aorusctl --test-gpu-watchdog [--max-clock <210..600>]");
        Console.WriteLine("  aorusctl --test-gpu-power-limit [--watts <45..140>]");
        Console.WriteLine("  aorusctl --check-stale-gpu-lock");
        Console.WriteLine("  aorusctl --sample-cpu-temp [--samples <1..30>] [--no-nvml]");
        Console.WriteLine("  aorusctl --analyze-session <telemetry.csv> [--hwinfo-csv <hwinfo.csv>] [--replay-governor]");
        Console.WriteLine("  aorusctl --list-hwinfo-temps");
        Console.WriteLine("  aorusctl --check-crash");
        Console.WriteLine("  aorusctl --set-charge-limit <50..95>");
        Console.WriteLine("  aorusctl --set-charge-full");
        Console.WriteLine("Options:");
        Console.WriteLine("  --interval <ms>      Poll interval in ms (default: 1000 for --cli/--governor, 500 for --diff)");
        Console.WriteLine("  --cpu-cutoff <C>     CPU thermal cutoff alert in C for --cli (default 92)");
        Console.WriteLine("  --gpu-cutoff <C>     GPU thermal cutoff alert in C for --cli (default 85)");
        Console.WriteLine("  --cpu-warn/clamp/stepdown  Governor CPU thresholds in C (defaults 87/95/80)");
        Console.WriteLine("  --gpu-warn/clamp/stepdown  Governor GPU thresholds in C (defaults 80/85/75)");
        Console.WriteLine("  --log <path>         Write CSV (--cli), diff log (--diff), or decision log (--governor)");
        Console.WriteLine("  --csv <path>         Optional 1s CSV telemetry log alongside --governor");
        Console.WriteLine("  --no-nvml            Skip NVML GPU polling");
    }
}
