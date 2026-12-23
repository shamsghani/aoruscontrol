using System.Diagnostics;
using System.Globalization;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Heimdall.Core.Hardware;
using Heimdall.Core.Models;
using Heimdall.Core.Services;

namespace Heimdall.Cli;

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
        bool testEcWatchdog = false;
        bool probeWmiCoupling = false;
        bool restoreDynamicBoost = false;
        bool gpuSweep = false;
        string? ecTarget = null;
        bool verifyCpuCaps = false;
        bool testPowerWatchdog = false;
        bool reclonePlan = false;
        bool verifyGpuLock = false;
        bool testGpuWatchdog = false;
        bool testGpuPowerLimit = false;
        bool checkStaleGpuLock = false;
        bool probeGpuBoost = false;
        bool sampleCpuTemp = false;
        bool checkCrash = false;
        bool replayGovernor = false;
        bool noHwinfo = false;
        bool listHwinfoTemps = false;
        string? analyzeSessionCsv = null;
        string? replayLegacyGpuCsv = null;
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
                case "--test-ec-watchdog":
                    testEcWatchdog = true;
                    break;
                case "--probe-wmi-coupling":
                    probeWmiCoupling = true;
                    break;
                case "--restore-dynamic-boost":
                    restoreDynamicBoost = true;
                    break;
                case "--gpu-sweep":
                    gpuSweep = true;
                    break;
                case "--target" when i + 1 < args.Length:
                    ecTarget = args[++i];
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
                case "--probe-gpu-boost":
                    probeGpuBoost = true;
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
                case "--replay-legacy-gpu" when i + 1 < args.Length:
                    replayLegacyGpuCsv = args[++i];
                    break;
                case "--replay-governor":
                    replayGovernor = true;
                    break;
                case "--no-hwinfo":
                    noHwinfo = true;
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
                      + (testFanWatchdog ? 1 : 0) + (testEcWatchdog ? 1 : 0) + (probeWmiCoupling ? 1 : 0) + (restoreDynamicBoost ? 1 : 0) + (gpuSweep ? 1 : 0) + (verifyCpuCaps ? 1 : 0) + (testPowerWatchdog ? 1 : 0)
                      + (reclonePlan ? 1 : 0) + (verifyGpuLock ? 1 : 0) + (testGpuWatchdog ? 1 : 0)
                      + (testGpuPowerLimit ? 1 : 0) + (checkStaleGpuLock ? 1 : 0) + (probeGpuBoost ? 1 : 0) + (sampleCpuTemp ? 1 : 0)
                      + (checkCrash ? 1 : 0) + (listHwinfoTemps ? 1 : 0) + (!string.IsNullOrWhiteSpace(analyzeSessionCsv) ? 1 : 0)
                      + (!string.IsNullOrWhiteSpace(replayLegacyGpuCsv) ? 1 : 0)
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

        if (!string.IsNullOrWhiteSpace(replayLegacyGpuCsv))
            return RunReplayLegacyGpu(replayLegacyGpuCsv);

        if (!string.IsNullOrWhiteSpace(analyzeSessionCsv))
            return RunAnalyzeSession(analyzeSessionCsv, hwinfoCsvPath, replayGovernor, noHwinfo);

        if (sampleCpuTemp)
            return RunSampleCpuTemp(sampleCount, noNvml);

        bool isWriteCommand = setChargeFull || setChargeLimit.HasValue ||
                              testFanWatchdog || testEcWatchdog || probeWmiCoupling || restoreDynamicBoost ||
                              gpuSweep || verifyCpuCaps || testPowerWatchdog || reclonePlan ||
                              verifyGpuLock || testGpuWatchdog || testGpuPowerLimit;
        if (isWriteCommand)
        {
            string? acceptedBios = AppSettingsStore.LoadV2().Stage7?.AcceptedBiosVersion;
            HardwareCompatibilityResult compat = HardwareCompatibilityGate.EvaluateLive(acceptedBiosVersion: acceptedBios);
            if (!HardwareCompatibilityGate.TryAllowCliWrite(compat, string.Join(" ", args), out string refusal))
            {
                Console.Error.WriteLine(refusal);
                return 3;
            }
        }

        if (setChargeFull || setChargeLimit.HasValue)
            return RunSetCharge(setChargeLimit, setChargeFull);

        if (testFanWatchdog)
            return RunTestFanWatchdog(fanDuty);

        if (testEcWatchdog)
            return RunTestEcWatchdog(ecTarget);

        if (probeWmiCoupling)
            return RunProbeWmiCoupling();

        if (restoreDynamicBoost)
            return RunRestoreDynamicBoost();

        if (gpuSweep)
            return RunGpuSweep();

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

        if (probeGpuBoost)
            return RunProbeGpuBoost();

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
            string? acceptedBios = AppSettingsStore.LoadV2().Stage7?.AcceptedBiosVersion;
            HardwareCompatibilityResult hwCompat = HardwareCompatibilityGate.EvaluateLive(acceptedBiosVersion: acceptedBios);
            TelemetrySnapshot snap = Capture(wmi, nvml, powerReader, clockReader, hwinfoReader, companionDetector, guard);
            logger.Write(snap);
            PrintSnapshotBlock(snap, wmi);
            Console.WriteLine();
            Console.WriteLine($"[Hardware Gate] {hwCompat.BadgeText}: {hwCompat.StatusReason}");
            return 0;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        Console.WriteLine($"Heimdall Read-Only Monitor | Admin={IsAdministrator()} | Interval={intervalMs}ms | Cutoffs: CPU>={cpuCutoff}C GPU>={gpuCutoff}C");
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

        Emit($"Heimdall -- GCC Toggle Diff Watcher (Read-Only) | {DateTime.Now:yyyy-MM-dd HH:mm:ss} | Admin={IsAdministrator()} | Interval={intervalMs}ms");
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
        var (state, msg) = guard.Evaluate(ec, gpu, hwinfo);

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
        Console.WriteLine($"Heimdall -- Read-Only Snapshot ({s.TimestampLocal:yyyy-MM-dd HH:mm:ss}) | Admin={IsAdministrator()}");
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
            int? pegOrSg = wmi.ReadPegOrSg();
            Console.WriteLine($"  GPU Flags  : DynBoost={s.Ec.DynamicBoostStatus}, AIBoost={s.Ec.AiBoostStatus}, PEGorSG={pegOrSg?.ToString() ?? "--"}");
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
            Console.WriteLine($"  Pkg/CoreMax: {s.Hwinfo.CpuPackageTempC} C / {s.Hwinfo.CoreMaxTempC} C | PkgPower={s.Hwinfo.CpuPackagePowerW} W | GPU Hotspot={s.Hwinfo.GpuHotspotTempC} C | GPU MemJunc={s.Hwinfo.GpuMemoryJunctionTempC} C | Flags={s.Hwinfo.ThrottleSummary}");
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

        Console.WriteLine($"Heimdall -- Temperature Governor [LOG-ONLY] | Admin={IsAdministrator()} | Interval={intervalMs}ms");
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
            var (gState, gMsg) = guard.Evaluate(ec, gpu, hwinfo);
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
            Console.Error.WriteLine("Could not locate heimdall-failsafe.exe. Build the solution first.");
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
            FixedFanOverrideOwned = true,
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
            Console.Error.WriteLine("Failed to launch heimdall-failsafe.exe.");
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

    private static int RunTestEcWatchdog(string? target)
    {
        string normalized = (target ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized is not ("nvthermal" or "autofan" or "stepfan" or "dynamicboost" or "aiboost"))
        {
            Console.Error.WriteLine("Invalid or missing --target. Specify one of: nvthermal, autofan, stepfan, dynamicboost, aiboost.");
            return 2;
        }

        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Access denied -- run --test-ec-watchdog from an Administrator PowerShell.");
            return 1;
        }

        var companionDetector = new CompanionProcessDetector();
        CompanionAppsStatus apps = companionDetector.GetSnapshot(DateTime.UtcNow);
        if (apps.GccRunning)
        {
            Console.Error.WriteLine("Refusing to run --test-ec-watchdog while GCC is running. Close GCC first.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        if (watchdogExe == null)
        {
            Console.Error.WriteLine("Could not locate heimdall-failsafe.exe. Build the solution first.");
            return 1;
        }

        using var reader = new GigabyteWmiReader();
        using var writer = new GigabyteWmiWriter();
        using var nvml = new NvmlReader();

        EcTelemetry baseline = reader.ReadSnapshot();
        if (!baseline.IsAvailable)
        {
            Console.Error.WriteLine($"Unable to read baseline EC state: {baseline.Error}");
            return 1;
        }

        int? basePeg = reader.ReadPegOrSg();
        GpuTelemetry baseGpu = nvml.ReadSnapshot();

        if (baseline.FixedFanStatus == 1)
        {
            Console.Error.WriteLine("Refusing to run --test-ec-watchdog while FixedFanStatus=1 (already in Fixed/Turbo mode).");
            return 1;
        }

        if ((baseline.CpuTempC.HasValue && baseline.CpuTempC.Value >= 70) ||
            (baseline.GpuTempC.HasValue && baseline.GpuTempC.Value >= 65) ||
            (baseGpu.TempC.HasValue && baseGpu.TempC.Value >= 65))
        {
            Console.Error.WriteLine($"Refusing to run --test-ec-watchdog because laptop is not idle (CPU={baseline.CpuTempC}C, GPU EC={baseline.GpuTempC}C, GPU NVML={baseGpu.TempC}C).");
            return 1;
        }

        int baselineVal = normalized switch
        {
            "nvthermal" => baseline.NvThermalTarget ?? 0,
            "autofan" => baseline.AutoFanStatus ?? 0,
            "stepfan" => baseline.StepFanStatus ?? 0,
            "dynamicboost" => baseline.DynamicBoostStatus ?? 0,
            "aiboost" => baseline.AiBoostStatus ?? 0,
            _ => 0
        };
        string setterMethodName = normalized switch
        {
            "nvthermal" => "SetNvThermalTarget",
            "autofan" => "SetAutoFanStatus",
            "stepfan" => "SetStepFanStatus",
            "dynamicboost" => "SetDynamicBoostStatus",
            "aiboost" => "SetAIBoostStatus",
            _ => throw new InvalidOperationException($"Unsupported target: {normalized}")
        };
        byte targetGetterVal = baselineVal == 0 ? (byte)1 : (byte)0;
        byte toggleSetterArg = GigabyteWmiWriter.ToSetterArg(setterMethodName, targetGetterVal);

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(logsDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(logsDir, $"watchdog-hb-{pid}.txt");
        string wdLogPath = Path.Combine(logsDir, $"watchdog-ec-{normalized}-{DateTime.Now:yyyyMMdd-HHmmss}.log");

        var state = new WatchdogState
        {
            ParentPid = pid,
            ParentStartTimeUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime(),
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            BaselineFixedFanStatus = baseline.FixedFanStatus ?? 0,
            BaselineAutoFanStatus = baseline.AutoFanStatus ?? 0,
            BaselineStepFanStatus = baseline.StepFanStatus ?? 0,
            BaselineNvThermalTarget = baseline.NvThermalTarget ?? 0,
            BaselineDynamicBoostStatus = baseline.DynamicBoostStatus ?? 0,
            BaselineAiBoostStatus = baseline.AiBoostStatus ?? 0,
            NvThermalTargetOverrideOwned = normalized == "nvthermal",
            AutoFanOverrideOwned = normalized == "autofan",
            StepFanOverrideOwned = normalized == "stepfan",
            DynamicBoostOverrideOwned = normalized == "dynamicboost",
            AiBoostOverrideOwned = normalized == "aiboost"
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
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            Console.Error.WriteLine("Failed to launch heimdall-failsafe.exe.");
            return 1;
        }

        Thread.Sleep(300);
        if (wdProc.HasExited)
        {
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            Console.Error.WriteLine($"Watchdog exited prematurely (ExitCode={wdProc.ExitCode}) before EC write. See: {wdLogPath}");
            return 1;
        }

        static string FormatSnap(string label, EcTelemetry ec, int? peg, GpuTelemetry gpu) =>
            $"{label,-10}: Fix={ec.FixedFanStatus} Auto={ec.AutoFanStatus} Step={ec.StepFanStatus} NvTgt={ec.NvThermalTarget} Dyn={ec.DynamicBoostStatus} AI={ec.AiBoostStatus} PEGorSG={peg?.ToString() ?? "--"} Duty={ec.CpuFanDutyRaw}/{ec.GpuFanDutyRaw} RPM={ec.Fan1Rpm}/{ec.Fan2Rpm} GpuPL={gpu.EnforcedPowerLimitWatts?.ToString("F1") ?? "--"}W GpuPwr={gpu.PowerWatts?.ToString("F1") ?? "--"}W Temps={ec.CpuTempC}/{ec.GpuTempC ?? gpu.TempC}C";

        EcFlagWriteResult WriteSetter(byte setterArg) => normalized switch
        {
            "nvthermal" => writer.SetNvThermalTarget(setterArg, reader),
            "autofan" => writer.SetAutoFanStatus(setterArg != 0, reader),
            "stepfan" => writer.SetStepFanStatus(setterArg != 0, reader),
            "dynamicboost" => writer.SetDynamicBoostStatus(setterArg, reader),
            "aiboost" => writer.SetAIBoostStatus(setterArg, reader),
            _ => throw new InvalidOperationException($"Unsupported target: {normalized}")
        };

        EcFlagWriteResult RestoreBaselineGetter(byte baselineGetter) => normalized switch
        {
            "nvthermal" => writer.RestoreNvThermalTargetToBaseline(baselineGetter, reader),
            "autofan" => writer.RestoreAutoFanToBaseline(baselineGetter, reader),
            "stepfan" => writer.RestoreStepFanToBaseline(baselineGetter, reader),
            "dynamicboost" => writer.RestoreDynamicBoostToBaseline(baselineGetter, reader),
            "aiboost" => writer.RestoreAIBoostToBaseline(baselineGetter, reader),
            _ => throw new InvalidOperationException($"Unsupported target: {normalized}")
        };

        int? ReadTargetGetter(EcTelemetry ec) => normalized switch
        {
            "nvthermal" => ec.NvThermalTarget,
            "autofan" => ec.AutoFanStatus,
            "stepfan" => ec.StepFanStatus,
            "dynamicboost" => ec.DynamicBoostStatus,
            "aiboost" => ec.AiBoostStatus,
            _ => null
        };

        Console.WriteLine($"Target    : {normalized} (getter {baselineVal} -> {targetGetterVal}, setterArg={toggleSetterArg}, inverted={GigabyteWmiWriter.IsGetterInverted(setterMethodName)})");
        Console.WriteLine(FormatSnap("Baseline", baseline, basePeg, baseGpu));
        Console.WriteLine($"Watchdog  : Started PID={wdProc.Id} ({watchdogExe})");
        Console.WriteLine($"ParentPID : {pid}  <-- Force-kill with: Stop-Process -Id {pid} -Force");
        Console.WriteLine($"WD Log    : {wdLogPath}");

        EcFlagWriteResult setRes = WriteSetter(toggleSetterArg);
        EcTelemetry afterWrite = reader.ReadSnapshot();
        int? settledGetter = ReadTargetGetter(afterWrite);
        if (settledGetter == baselineVal)
        {
            // Re-read over 3 s before concluding the write had no effect; do NOT write again!
            for (int r = 1; r <= 3; r++)
            {
                Thread.Sleep(1000);
                afterWrite = reader.ReadSnapshot();
                settledGetter = ReadTargetGetter(afterWrite);
                if (settledGetter != baselineVal) break;
            }
        }
        int? afterPeg = reader.ReadPegOrSg();
        GpuTelemetry afterGpu = nvml.ReadSnapshot();
        Console.WriteLine($"WriteRes  : Success={setRes.Success} Verified={setRes.Verified} Msg={setRes.Message}");
        Console.WriteLine(FormatSnap("AfterWrite", afterWrite, afterPeg, afterGpu));

        if (!setRes.Success || settledGetter != targetGetterVal)
        {
            if (settledGetter == baselineVal)
            {
                Console.Error.WriteLine($"NO_CHANGE: {normalized} getter stayed at baseline ({baselineVal}) after 3s re-read; NOT writing again and halting.");
            }
            else
            {
                Console.Error.WriteLine($"UNEXPECTED: {normalized} getter={settledGetter?.ToString() ?? "null"} (expected {targetGetterVal}) -- restoring baseline via getter-source-of-truth and stopping.");
                EcFlagWriteResult restoreRes = RestoreBaselineGetter((byte)Math.Clamp(baselineVal, 0, 1));
                Console.WriteLine($"Restore   : Success={restoreRes.Success} Verified={restoreRes.Verified} Msg={restoreRes.Message}");
            }
            WatchdogProtocol.SaveState(statePath, state with { CleanExit = true });
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        Console.WriteLine("Heartbeat running (500ms). Press Ctrl+C for clean restore, or force-kill this PID to test watchdog.");
        int tick = 0;
        while (!cts.Token.IsCancellationRequested)
        {
            if (wdProc.HasExited)
            {
                Console.Error.WriteLine($"ALERT: Watchdog exited unexpectedly (ExitCode={wdProc.ExitCode})! Restoring {normalized} immediately. See: {wdLogPath}");
                EcFlagWriteResult emergencyRel = RestoreBaselineGetter((byte)Math.Clamp(baselineVal, 0, 1));
                Console.WriteLine($"Emergency : Success={emergencyRel.Success} Verified={emergencyRel.Verified} Msg={emergencyRel.Message}");
                WatchdogProtocol.SaveState(statePath, state with { CleanExit = true });
                return 1;
            }

            WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);
            if (tick % 4 == 0)
            {
                EcTelemetry snap = reader.ReadSnapshot();
                Console.WriteLine($"  [{DateTime.Now:HH:mm:ss}] {FormatSnap("Live", snap, reader.ReadPegOrSg(), nvml.ReadSnapshot())}");
            }
            tick++;
            try { Task.Delay(500, cts.Token).GetAwaiter().GetResult(); }
            catch (OperationCanceledException) { break; }
        }

        Console.WriteLine($"Ctrl+C received -- restoring {normalized} back to {baselineVal}...");
        EcFlagWriteResult relRes = RestoreBaselineGetter((byte)Math.Clamp(baselineVal, 0, 1));
        Console.WriteLine($"Restore   : Success={relRes.Success} Verified={relRes.Verified} Msg={relRes.Message}");
        WatchdogProtocol.SaveState(statePath, state with { CleanExit = true });
        Thread.Sleep(3000);
        Console.WriteLine(FormatSnap("After +3s", reader.ReadSnapshot(), reader.ReadPegOrSg(), nvml.ReadSnapshot()));
        return (relRes.Success && relRes.Verified) ? 0 : 1;
    }

    private static int RunProbeWmiCoupling()
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Access denied -- run --probe-wmi-coupling from an Administrator PowerShell.");
            return 1;
        }

        var companionDetector = new CompanionProcessDetector();
        if (companionDetector.GetSnapshot(DateTime.UtcNow).GccRunning)
        {
            Console.Error.WriteLine("Refusing to run --probe-wmi-coupling while GCC is running. Close GCC first.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        if (watchdogExe == null)
        {
            Console.Error.WriteLine("Could not locate heimdall-failsafe.exe. Build the solution first.");
            return 1;
        }

        using var reader = new GigabyteWmiReader();
        using var writer = new GigabyteWmiWriter();
        using var nvml = new NvmlReader();

        EcTelemetry baseline = reader.ReadSnapshot();
        if (!baseline.IsAvailable)
        {
            Console.Error.WriteLine($"Unable to read baseline EC state: {baseline.Error}");
            return 1;
        }

        GpuTelemetry baseGpu = nvml.ReadSnapshot();
        if (baseline.FixedFanStatus == 1)
        {
            Console.Error.WriteLine("Refusing to run --probe-wmi-coupling while FixedFanStatus=1 (already in Fixed/Turbo mode).");
            return 1;
        }

        if ((baseline.CpuTempC.HasValue && baseline.CpuTempC.Value >= 70) ||
            (baseline.GpuTempC.HasValue && baseline.GpuTempC.Value >= 65) ||
            (baseGpu.TempC.HasValue && baseGpu.TempC.Value >= 65))
        {
            Console.Error.WriteLine($"Refusing to run --probe-wmi-coupling because laptop is not idle (CPU={baseline.CpuTempC}C, GPU EC={baseline.GpuTempC}C, GPU NVML={baseGpu.TempC}C).");
            return 1;
        }

        if (baseline.DynamicBoostStatus != 0 || (baseGpu.EnforcedPowerLimitWatts.HasValue && baseGpu.EnforcedPowerLimitWatts.Value < 100.0))
        {
            Console.Error.WriteLine($"Refusing to run --probe-wmi-coupling because Dynamic Boost is not at baseline (DynBoost={baseline.DynamicBoostStatus}, GpuPL={baseGpu.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W). Run --restore-dynamic-boost first.");
            return 1;
        }

        string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logsDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(logsDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(logsDir, $"watchdog-hb-{pid}.txt");
        string wdLogPath = Path.Combine(logsDir, $"watchdog-probe-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        string probeLogPath = Path.Combine(logsDir, $"wmi-coupling-probe-{DateTime.Now:yyyyMMdd-HHmmss}.log");

        using var probeFs = new FileStream(probeLogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        using var probeLog = new StreamWriter(probeFs, new UTF8Encoding(false)) { AutoFlush = true };

        void Log(string msg)
        {
            string line = $"[{DateTime.Now:HH:mm:ss.fff}] {msg}";
            Console.WriteLine(line);
            probeLog.WriteLine(line);
        }

        int baseFixed = baseline.FixedFanStatus ?? 0;
        int baseAuto = baseline.AutoFanStatus ?? 0;
        int baseStep = baseline.StepFanStatus ?? 0;
        int baseNvTgt = baseline.NvThermalTarget ?? 0;

        WatchdogState curState = new()
        {
            ParentPid = pid,
            ParentStartTimeUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime(),
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            BaselineFixedFanStatus = baseFixed,
            BaselineAutoFanStatus = baseAuto,
            BaselineStepFanStatus = baseStep,
            BaselineNvThermalTarget = baseNvTgt,
            BaselineDynamicBoostStatus = baseline.DynamicBoostStatus ?? 0,
            BaselineAiBoostStatus = baseline.AiBoostStatus ?? 0
        };

        void SaveOwnership(bool fixedOwned, bool autoOwned, bool stepOwned)
        {
            curState = curState with
            {
                FixedFanOverrideOwned = fixedOwned,
                AutoFanOverrideOwned = autoOwned,
                StepFanOverrideOwned = stepOwned
            };
            WatchdogProtocol.SaveState(statePath, curState);
        }

        EcTelemetry LogSnap(string label)
        {
            EcTelemetry ec = reader.ReadSnapshot();
            int? peg = reader.ReadPegOrSg();
            GpuTelemetry gpu = nvml.ReadSnapshot();
            string pState = gpu.PState.HasValue ? $"P{gpu.PState.Value}" : "--";
            Log($"{label,-18}: Fix={ec.FixedFanStatus} Auto={ec.AutoFanStatus} Step={ec.StepFanStatus} NvTgt={ec.NvThermalTarget} Dyn={ec.DynamicBoostStatus} AI={ec.AiBoostStatus} PEGorSG={peg?.ToString() ?? "--"} Duty={ec.CpuFanDutyRaw}/{ec.GpuFanDutyRaw} RPM={ec.Fan1Rpm}/{ec.Fan2Rpm} GpuPL={gpu.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W GpuPwr={gpu.PowerWatts?.ToString("F1") ?? "--"}W {pState} Temps={ec.CpuTempC}/{ec.GpuTempC ?? gpu.TempC}C");
            return ec;
        }

        bool FlagsMatchBaseline(EcTelemetry ec) =>
            ec.FixedFanStatus == baseFixed &&
            ec.AutoFanStatus == baseAuto &&
            ec.StepFanStatus == baseStep &&
            ec.NvThermalTarget == baseNvTgt;

        WatchdogProtocol.SaveState(statePath, curState);
        WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);

        using Process? wdProc = Process.Start(new ProcessStartInfo(watchdogExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{statePath}\" --heartbeat \"{hbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });

        if (wdProc == null)
        {
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            Log("ERROR: Failed to launch heimdall-failsafe.exe.");
            return 1;
        }

        Thread.Sleep(300);
        if (wdProc.HasExited)
        {
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            Log($"ERROR: Watchdog exited prematurely (ExitCode={wdProc.ExitCode}). See: {wdLogPath}");
            return 1;
        }

        using var hbTimer = new System.Threading.Timer(_ =>
        {
            try { WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow); } catch { /* ignore */ }
        }, null, 0, 500);

        bool completedCleanly = false;
        try
        {
            Log("=== STAGE 6a-live WMI COUPLING PROBE START (Verified Setters Only; Zero SetFanModeNotify) ===");
            Log($"Watchdog PID={wdProc.Id} | WD Log={wdLogPath} | Probe Log={probeLogPath}");
            LogSnap("Baseline");

            // Probe 1: AutoFan=1 15s GPU ceiling settle + Fixed 1->0 interaction
            Log("--- Probe 1: AutoFan=1 (15s GpuPL settle) + Fixed 1->0 coupling ---");
            SaveOwnership(fixedOwned: false, autoOwned: true, stepOwned: false);
            EcFlagWriteResult autoOn = writer.SetAutoFanStatus(true, reader);
            Log($"SetAutoFanStatus(1): Success={autoOn.Success} Verified={autoOn.Verified} Msg={autoOn.Message}");
            if (!autoOn.Success || !autoOn.Verified)
                throw new InvalidOperationException($"Unexpected EC result on SetAutoFanStatus(1): {autoOn.Message}");

            int[] settleMarks = [1, 3, 6, 10, 15];
            int elapsed = 0;
            foreach (int mark in settleMarks)
            {
                Thread.Sleep((mark - elapsed) * 1000);
                elapsed = mark;
                LogSnap($"Auto1 +{mark}s");
            }

            SaveOwnership(fixedOwned: true, autoOwned: true, stepOwned: false);
            FanWriteResult fixOnAuto = writer.SetFixedFans(180, reader);
            Log($"SetFixedFans(180) on Auto=1: Success={fixOnAuto.Success} Verified={fixOnAuto.Verified} Msg={fixOnAuto.Message}");
            if (!fixOnAuto.Success || !fixOnAuto.Verified)
                throw new InvalidOperationException($"Unexpected EC result on SetFixedFans(180) with Auto=1: {fixOnAuto.Message}");
            Thread.Sleep(2000);
            LogSnap("Auto1+Fix1 +2s");

            FanWriteResult relOnAuto = writer.ReleaseFixedFans(reader);
            Log($"ReleaseFixedFans() on Auto=1: Success={relOnAuto.Success} Verified={relOnAuto.Verified} Msg={relOnAuto.Message}");
            Thread.Sleep(2000);
            LogSnap("Auto1+Fix0 +2s");

            EcFlagWriteResult autoRestore = writer.SetAutoFanStatus(baseAuto != 0, reader);
            Log($"Restore AutoFan({baseAuto}): Success={autoRestore.Success} Verified={autoRestore.Verified} Msg={autoRestore.Message}");
            Thread.Sleep(3000);
            EcTelemetry afterP1 = LogSnap("After Probe 1");
            if (!FlagsMatchBaseline(afterP1))
                throw new InvalidOperationException("Baseline flags did not match after Probe 1.");
            SaveOwnership(fixedOwned: false, autoOwned: false, stepOwned: false);

            // Probe 2: StepFan=1 + Fixed 1->0 interaction
            Log("--- Probe 2: StepFan=1 + Fixed 1->0 coupling ---");
            SaveOwnership(fixedOwned: false, autoOwned: false, stepOwned: true);
            EcFlagWriteResult stepOn = writer.SetStepFanStatus(true, reader);
            Log($"SetStepFanStatus(1): Success={stepOn.Success} Verified={stepOn.Verified} Msg={stepOn.Message}");
            if (!stepOn.Success || !stepOn.Verified)
                throw new InvalidOperationException($"Unexpected EC result on SetStepFanStatus(1): {stepOn.Message}");
            Thread.Sleep(1000);
            LogSnap("Step1 +1s");
            Thread.Sleep(3000);
            LogSnap("Step1 +4s");

            SaveOwnership(fixedOwned: true, autoOwned: false, stepOwned: true);
            FanWriteResult fixOnStep = writer.SetFixedFans(180, reader);
            Log($"SetFixedFans(180) on Step=1: Success={fixOnStep.Success} Verified={fixOnStep.Verified} Msg={fixOnStep.Message}");
            if (!fixOnStep.Success || !fixOnStep.Verified)
                throw new InvalidOperationException($"Unexpected EC result on SetFixedFans(180) with Step=1: {fixOnStep.Message}");
            Thread.Sleep(2000);
            LogSnap("Step1+Fix1 +2s");

            FanWriteResult relOnStep = writer.ReleaseFixedFans(reader);
            Log($"ReleaseFixedFans() on Step=1: Success={relOnStep.Success} Verified={relOnStep.Verified} Msg={relOnStep.Message}");
            Thread.Sleep(2000);
            LogSnap("Step1+Fix0 +2s");

            EcFlagWriteResult stepRestore = writer.SetStepFanStatus(baseStep != 0, reader);
            Log($"Restore StepFan({baseStep}): Success={stepRestore.Success} Verified={stepRestore.Verified} Msg={stepRestore.Message}");
            Thread.Sleep(3000);
            EcTelemetry afterP2 = LogSnap("After Probe 2");
            if (!FlagsMatchBaseline(afterP2))
                throw new InvalidOperationException("Baseline flags did not match after Probe 2.");
            SaveOwnership(fixedOwned: false, autoOwned: false, stepOwned: false);

            // Probe 3: Fixed=1 + Step=1 (Turbo flag combo without SetFanModeNotify, 6s GPU ceiling check)
            Log("--- Probe 3: Fixed=1 + Step=1 (Turbo combo without SetFanModeNotify, 6s GpuPL check) ---");
            SaveOwnership(fixedOwned: true, autoOwned: false, stepOwned: true);
            EcFlagWriteResult stepTurbo = writer.SetStepFanStatus(true, reader);
            Log($"SetStepFanStatus(1): Success={stepTurbo.Success} Verified={stepTurbo.Verified} Msg={stepTurbo.Message}");
            if (!stepTurbo.Success || !stepTurbo.Verified)
                throw new InvalidOperationException($"Unexpected EC result on SetStepFanStatus(1) in Probe 3: {stepTurbo.Message}");
            FanWriteResult fixTurbo = writer.SetFixedFans(180, reader);
            Log($"SetFixedFans(180): Success={fixTurbo.Success} Verified={fixTurbo.Verified} Msg={fixTurbo.Message}");
            if (!fixTurbo.Success || !fixTurbo.Verified)
                throw new InvalidOperationException($"Unexpected EC result on SetFixedFans(180) in Probe 3: {fixTurbo.Message}");

            int[] turboMarks = [1, 3, 6];
            elapsed = 0;
            foreach (int mark in turboMarks)
            {
                Thread.Sleep((mark - elapsed) * 1000);
                elapsed = mark;
                LogSnap($"Fix1+Step1 +{mark}s");
            }

            FanWriteResult relTurbo = writer.ReleaseFixedFans(reader);
            Log($"ReleaseFixedFans(): Success={relTurbo.Success} Verified={relTurbo.Verified} Msg={relTurbo.Message}");
            EcFlagWriteResult stepTurboRestore = writer.SetStepFanStatus(baseStep != 0, reader);
            Log($"Restore StepFan({baseStep}): Success={stepTurboRestore.Success} Verified={stepTurboRestore.Verified} Msg={stepTurboRestore.Message}");
            Thread.Sleep(3000);
            EcTelemetry afterP3 = LogSnap("After Probe 3");
            if (!FlagsMatchBaseline(afterP3))
                throw new InvalidOperationException("Baseline flags did not match after Probe 3.");
            SaveOwnership(fixedOwned: false, autoOwned: false, stepOwned: false);

            Log("=== STAGE 6a-live WMI COUPLING PROBE COMPLETE (BASELINE RESTORED) ===");
            completedCleanly = true;
            return 0;
        }
        catch (Exception ex)
        {
            Log($"ABORT: {ex.Message}");
            HardwareFailsafeRestorer.Restore(curState, statePath, new LiveFailsafeHardwareOps(reader, writer), msg => Log($"[FAILSAFE] {msg}"));
            LogSnap("After Failsafe");
            return 1;
        }
        finally
        {
            hbTimer.Change(Timeout.Infinite, Timeout.Infinite);
            WatchdogProtocol.SaveState(statePath, curState with { CleanExit = true });
            try
            {
                if (!wdProc.HasExited)
                    wdProc.WaitForExit(2000);
            }
            catch { /* ignore */ }
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            Log($"Probe finished (Clean={completedCleanly}). Log: {probeLogPath}");
        }
    }

    private static int RunRestoreDynamicBoost()
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Access denied -- run --restore-dynamic-boost from an Administrator PowerShell.");
            return 1;
        }

        var companionDetector = new CompanionProcessDetector();
        if (companionDetector.GetSnapshot(DateTime.UtcNow).GccRunning)
        {
            Console.Error.WriteLine("Refusing to run --restore-dynamic-boost while GCC is running. Close GCC first.");
            return 1;
        }

        using var reader = new GigabyteWmiReader();
        using var writer = new GigabyteWmiWriter();
        using var nvml = new NvmlReader();

        EcTelemetry before = reader.ReadSnapshot();
        GpuTelemetry beforeGpu = nvml.ReadSnapshot();
        if (!before.IsAvailable)
        {
            Console.Error.WriteLine($"Unable to read EC state: {before.Error}");
            return 1;
        }

        if ((before.CpuTempC.HasValue && before.CpuTempC.Value >= 70) ||
            (before.GpuTempC.HasValue && before.GpuTempC.Value >= 65) ||
            (beforeGpu.TempC.HasValue && beforeGpu.TempC.Value >= 65))
        {
            Console.Error.WriteLine($"Refusing to run --restore-dynamic-boost because laptop is not idle (CPU={before.CpuTempC}C, GPU={before.GpuTempC ?? beforeGpu.TempC}C).");
            return 1;
        }

        Console.WriteLine($"Before    : Dyn={before.DynamicBoostStatus} AI={before.AiBoostStatus} Fix={before.FixedFanStatus} Auto={before.AutoFanStatus} Step={before.StepFanStatus} NvTgt={before.NvThermalTarget} PEGorSG={reader.ReadPegOrSg()?.ToString() ?? "--"} GpuPL={beforeGpu.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W Temps={before.CpuTempC}/{before.GpuTempC ?? beforeGpu.TempC}C");
        if (before.DynamicBoostStatus == 0 && (!beforeGpu.EnforcedPowerLimitWatts.HasValue || beforeGpu.EnforcedPowerLimitWatts.Value >= 100.0))
        {
            Console.WriteLine("Already at baseline (DynBoost=0, GpuPL >= 100 W). No write issued.");
            return 0;
        }

        // Observed inverted polarity: SetDynamicBoostStatus(1) -> GetDynamicBoostStatus()==0 (ON, ~110-115W)
        EcFlagWriteResult writeRes = writer.SetDynamicBoostStatus(1, reader);
        Console.WriteLine($"Write     : Success={writeRes.Success} Verified={writeRes.Verified} Msg={writeRes.Message}");

        Thread.Sleep(1000);
        EcTelemetry snap1 = reader.ReadSnapshot();
        GpuTelemetry gpu1 = nvml.ReadSnapshot();
        Console.WriteLine($"After +1s : Dyn={snap1.DynamicBoostStatus} GpuPL={gpu1.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W GpuPwr={gpu1.PowerWatts?.ToString("F1") ?? "--"}W");

        Thread.Sleep(2000);
        EcTelemetry snap3 = reader.ReadSnapshot();
        GpuTelemetry gpu3 = nvml.ReadSnapshot();
        Console.WriteLine($"After +3s : Dyn={snap3.DynamicBoostStatus} GpuPL={gpu3.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W GpuPwr={gpu3.PowerWatts?.ToString("F1") ?? "--"}W Fix={snap3.FixedFanStatus} Auto={snap3.AutoFanStatus} Step={snap3.StepFanStatus} NvTgt={snap3.NvThermalTarget} AI={snap3.AiBoostStatus}");

        bool ok = snap3.DynamicBoostStatus == 0 && gpu3.EnforcedPowerLimitWatts.HasValue && gpu3.EnforcedPowerLimitWatts.Value >= 100.0;
        Console.WriteLine($"Result    : {(ok ? "PASS -- Dynamic Boost restored to baseline (Dyn=0, GpuPL >= 100 W)" : "FAIL -- baseline not confirmed by getters")}");
        return ok ? 0 : 1;
    }

    private static int RunGpuSweep()
    {
        if (!IsAdministrator())
        {
            Console.Error.WriteLine("Access denied -- run --gpu-sweep from an Administrator PowerShell.");
            return 1;
        }

        var companionDetector = new CompanionProcessDetector();
        CompanionAppsStatus apps = companionDetector.GetSnapshot(DateTime.UtcNow);
        if (apps.GccRunning || apps.AfterburnerRunning)
        {
            Console.Error.WriteLine($"Refusing to run --gpu-sweep while GCC ({apps.GccRunning}) or MSI Afterburner ({apps.AfterburnerRunning}) is running. Close both first.");
            return 1;
        }

        string? watchdogExe = ResolveWatchdogExePath();
        if (watchdogExe == null)
        {
            Console.Error.WriteLine("Could not locate heimdall-failsafe.exe. Build the solution first.");
            return 1;
        }

        using var reader = new GigabyteWmiReader();
        using var writer = new GigabyteWmiWriter();
        using var nvml = new NvmlReader();
        var powerReader = new WindowsPowerReader();
        using var clockReader = new PassiveCoreClockReader();
        using var hwinfoReader = new HwinfoSharedMemoryReader();

        EcTelemetry baseline = reader.ReadSnapshot();
        GpuTelemetry baseGpu = nvml.ReadSnapshot();
        PowerPlanTelemetry basePower = powerReader.ReadSnapshot();
        HwinfoTelemetry baseHw = hwinfoReader.ReadSnapshot();

        if (!baseline.IsAvailable)
        {
            Console.Error.WriteLine($"Unable to read baseline EC state: {baseline.Error}");
            return 1;
        }
        if (basePower.OnAcPower != true)
        {
            Console.Error.WriteLine("Refusing to run --gpu-sweep off AC power. Plug in the 230 W adapter first.");
            return 1;
        }
        if (baseline.FixedFanStatus != 0)
        {
            Console.Error.WriteLine($"Refusing to run --gpu-sweep while FixedFanStatus={baseline.FixedFanStatus} (expected 0 / Normal baseline).");
            return 1;
        }
        if (baseline.DynamicBoostStatus != 0)
        {
            Console.Error.WriteLine($"Refusing to run --gpu-sweep because Dynamic Boost is not at baseline (DynBoost={baseline.DynamicBoostStatus}, GpuPL={baseGpu.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W). Run --restore-dynamic-boost first.");
            return 1;
        }
        if ((baseline.CpuTempC.HasValue && baseline.CpuTempC.Value >= 70) ||
            (baseline.GpuTempC.HasValue && baseline.GpuTempC.Value >= 65) ||
            (baseGpu.TempC.HasValue && baseGpu.TempC.Value >= 65))
        {
            Console.Error.WriteLine($"Refusing to run --gpu-sweep because laptop is not idle (CPU={baseline.CpuTempC}C, GPU EC={baseline.GpuTempC}C, GPU NVML={baseGpu.TempC}C).");
            return 1;
        }
        if (!baseHw.IsAvailable)
        {
            Console.WriteLine("WARNING: HWiNFO64 Shared Memory is not running -- GPU Hotspot and CPU Package Power will not be logged.");
        }

        string sweepDir = Path.Combine(AppContext.BaseDirectory, "logs", $"gpu-sweep-{DateTime.Now:yyyyMMdd-HHmmss}");
        Directory.CreateDirectory(sweepDir);
        int pid = Environment.ProcessId;
        string statePath = Path.Combine(sweepDir, $"watchdog-state-{pid}.json");
        string hbPath = Path.Combine(sweepDir, $"watchdog-hb-{pid}.txt");
        string markerPath = Path.Combine(sweepDir, "gpu-clock-lock.marker");
        string wdLogPath = Path.Combine(sweepDir, $"watchdog-sweep-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        string sessionLogPath = Path.Combine(sweepDir, "sweep-session.log");

        using var logFs = new FileStream(sessionLogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        using var sessionLog = new StreamWriter(logFs, new UTF8Encoding(false)) { AutoFlush = true };
        void Log(string msg)
        {
            string line = $"[{DateTime.Now:HH:mm:ss.fff}] {msg}";
            Console.WriteLine(line);
            sessionLog.WriteLine(line);
        }

        WatchdogState curState = new()
        {
            ParentPid = pid,
            ParentStartTimeUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime(),
            CreatedUtc = DateTime.UtcNow,
            CleanExit = false,
            BaselineFixedFanStatus = baseline.FixedFanStatus ?? 0,
            BaselineAutoFanStatus = baseline.AutoFanStatus ?? 0,
            BaselineStepFanStatus = baseline.StepFanStatus ?? 0,
            BaselineNvThermalTarget = baseline.NvThermalTarget ?? 0,
            BaselineDynamicBoostStatus = baseline.DynamicBoostStatus ?? 0,
            BaselineAiBoostStatus = baseline.AiBoostStatus ?? 0
        };

        void SaveOwnership(bool fixedOwned, bool dynOwned, bool gpuLocked)
        {
            curState = curState with
            {
                FixedFanOverrideOwned = fixedOwned,
                DynamicBoostOverrideOwned = dynOwned,
                GpuClocksLocked = gpuLocked
            };
            WatchdogProtocol.SaveState(statePath, curState);
        }

        WatchdogProtocol.SaveState(statePath, curState);
        WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow);

        using Process? wdProc = Process.Start(new ProcessStartInfo(watchdogExe)
        {
            Arguments = $"--parent-pid {pid} --state \"{statePath}\" --heartbeat \"{hbPath}\" --timeout-ms 5000 --log \"{wdLogPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (wdProc == null)
        {
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            Log("ERROR: Failed to launch heimdall-failsafe.exe.");
            return 1;
        }
        Thread.Sleep(300);
        if (wdProc.HasExited)
        {
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);
            Log($"ERROR: Watchdog exited prematurely (ExitCode={wdProc.ExitCode}). See: {wdLogPath}");
            return 1;
        }

        using var hbTimer = new System.Threading.Timer(_ =>
        {
            try { WatchdogProtocol.TouchHeartbeat(hbPath, DateTime.UtcNow); } catch { /* ignore */ }
        }, null, 0, 500);

        static double? ParseOptionalDouble(string? raw) =>
            double.TryParse((raw ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v > 0 ? v : null;

        var summaries = new List<GpuSweepRunSummary>();
        bool completedCleanly = false;
        try
        {
            Log("=== GPU FRAME-RATE SWEEP (Fixed 229/229 Fans, 6 Runs) ===");
            Log($"Output folder: {sweepDir} | Watchdog PID={wdProc.Id}");
            Log($"Alarms active: CPU>=88C, GPU>=82C (max EC/NVML), Hotspot>=98C, confirmed AC drain");

            SaveOwnership(fixedOwned: true, dynOwned: false, gpuLocked: false);
            FanWriteResult fanRes = writer.SetFixedFans(GigabyteWmiWriter.MaxOverrideFanDuty, reader);
            Log($"SetFixedFans(229): Success={fanRes.Success} Verified={fanRes.Verified} Msg={fanRes.Message}");
            if (!fanRes.Success || !fanRes.Verified)
                throw new InvalidOperationException($"Failed to set Fixed 229/229 fans: {fanRes.Message}");

            bool stopAll = false;
            foreach (GpuSweepRunSpec spec in GpuSweepAnalyzer.DefaultRuns)
            {
                if (stopAll) break;
                Console.WriteLine();
                Log($"--- RUN {spec.RunNumber}/6: {spec.DisplayName} ---");

                while (true)
                {
                    EcTelemetry coolEc = reader.ReadSnapshot();
                    GpuTelemetry coolGpu = nvml.ReadSnapshot();
                    int? gTemp = coolEc.GpuTempC.HasValue && coolGpu.TempC.HasValue
                        ? Math.Max(coolEc.GpuTempC.Value, coolGpu.TempC.Value)
                        : (coolEc.GpuTempC ?? coolGpu.TempC);
                    Console.Write($"Cooldown check: CPU={coolEc.CpuTempC?.ToString() ?? "--"}C, GPU={gTemp?.ToString() ?? "--"}C (target <=65C / <=55C). Press Enter to arm Run {spec.RunNumber}, or 'q' to quit: ");
                    string? resp = Console.ReadLine();
                    if (string.Equals(resp?.Trim(), "q", StringComparison.OrdinalIgnoreCase))
                    {
                        Log("User requested early stop before run.");
                        stopAll = true;
                        break;
                    }
                    break;
                }
                if (stopAll) break;

                // Verify clean pre-run baseline
                EcTelemetry preEc = reader.ReadSnapshot();
                GpuTelemetry preGpu = nvml.ReadSnapshot();
                if (preEc.FixedFanStatus != 1 || preEc.DynamicBoostStatus != 0)
                {
                    throw new InvalidOperationException($"Pre-run baseline check failed before Run {spec.RunNumber}: Fix={preEc.FixedFanStatus}, Dyn={preEc.DynamicBoostStatus}, GpuPL={preGpu.EnforcedPowerLimitWatts:F1}W");
                }

                // Apply run lever
                if (spec.DisableDynamicBoost)
                {
                    SaveOwnership(fixedOwned: true, dynOwned: true, gpuLocked: false);
                    EcFlagWriteResult dynOff = writer.SetDynamicBoostStatus(0, reader);
                    Thread.Sleep(500);
                    GpuTelemetry checkGpu = nvml.ReadSnapshot();
                    Log($"Apply DynBoost OFF: Success={dynOff.Success} Verified={dynOff.Verified} GpuPL={checkGpu.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W Msg={dynOff.Message}");
                    if (!dynOff.Success || !dynOff.Verified || (checkGpu.EnforcedPowerLimitWatts.HasValue && checkGpu.EnforcedPowerLimitWatts.Value > 96.5))
                        throw new InvalidOperationException($"Dynamic Boost OFF verification failed before Run {spec.RunNumber}.");
                }
                else if (spec.LockMaxClockMHz.HasValue)
                {
                    SaveOwnership(fixedOwned: true, dynOwned: false, gpuLocked: true);
                    GpuClockActionResult lockRes = GpuClockController.LockGpuClocks(GpuClockController.MinSupportedClockMHz, spec.LockMaxClockMHz.Value, markerPath);
                    Log($"Apply GPU lock 210..{spec.LockMaxClockMHz.Value}: Success={lockRes.Success} Verified={lockRes.Verified} Msg={lockRes.Message}");
                    if (!lockRes.Success)
                        throw new InvalidOperationException($"GPU clock lock failed before Run {spec.RunNumber}: {lockRes.Message}");
                }

                Console.Write($"Run {spec.RunNumber} armed. Press Enter RIGHT WHEN you click 'Run Benchmark' in Cyberpunk 2077: ");
                _ = Console.ReadLine();

                string runCsv = Path.Combine(sweepDir, $"{spec.Slug}.csv");
                using var csvLogger = new CsvTelemetryLogger();
                csvLogger.Start(runCsv, trackSessionMarker: false);

                var guard = new ThermalGuard
                {
                    CpuWarnC = 84,
                    CpuCutoffC = 88,
                    GpuWarnC = 79,
                    GpuCutoffC = 82,
                    GpuHotspotCutoffC = 98,
                    ConsecutiveSamplesRequired = 2
                };

                Log($"Logging Run {spec.RunNumber} -> {runCsv} (press Enter when benchmark results screen appears)...");
                bool aborted = false;
                string? abortReason = null;
                while (true)
                {
                    if (wdProc.HasExited)
                    {
                        aborted = true;
                        abortReason = $"Watchdog exited unexpectedly (ExitCode={wdProc.ExitCode})";
                        break;
                    }

                    DateTime nowUtc = DateTime.UtcNow;
                    EcTelemetry ec = reader.ReadSnapshot();
                    GpuTelemetry gpu = nvml.ReadSnapshot();
                    PowerPlanTelemetry power = powerReader.ReadSnapshot();
                    CpuClockTelemetry clocks = clockReader.ReadSnapshot();
                    HwinfoTelemetry hwinfo = hwinfoReader.ReadSnapshot();
                    CompanionAppsStatus curApps = companionDetector.GetSnapshot(nowUtc);
                    var (gState, gMsg) = guard.Evaluate(ec, gpu, hwinfo);

                    csvLogger.Write(new TelemetrySnapshot
                    {
                        TimestampUtc = nowUtc,
                        TimestampLocal = nowUtc.ToLocalTime(),
                        Ec = ec,
                        Gpu = gpu,
                        Power = power,
                        CpuClocks = clocks,
                        Hwinfo = hwinfo,
                        CompanionApps = curApps,
                        GuardState = gState,
                        GuardMessage = gMsg
                    });

                    int? gDisp = ec.GpuTempC.HasValue && gpu.TempC.HasValue ? Math.Max(ec.GpuTempC.Value, gpu.TempC.Value) : (ec.GpuTempC ?? gpu.TempC);
                    Console.WriteLine($"  [{DateTime.Now:HH:mm:ss}] CPU={ec.CpuTempC?.ToString() ?? "--"}C GPU={gDisp?.ToString() ?? "--"}C(EC:{ec.GpuTempC}/NV:{gpu.TempC}) Hot={hwinfo.GpuHotspotTempC?.ToString("F1") ?? "--"}C Pwr={gpu.PowerWatts?.ToString("F1") ?? "--"}/{gpu.EnforcedPowerLimitWatts?.ToString("F1") ?? "--"}W Clk={gpu.GraphicsClockMHz?.ToString() ?? "--"}MHz Util={gpu.GpuUtilPct?.ToString() ?? "--"}%");

                    if (gState == GuardState.Cutoff)
                    {
                        aborted = true;
                        abortReason = gMsg;
                        try { Console.Beep(1200, 500); } catch { /* ignore */ }
                        Log($"*** ABORT ALARM: {abortReason} ***");
                        break;
                    }
                    if (power.IsDrainingOnAc)
                    {
                        aborted = true;
                        abortReason = $"Confirmed AC battery drain ({power.BatteryRateWatts:F1} W)";
                        try { Console.Beep(1200, 500); } catch { /* ignore */ }
                        Log($"*** ABORT ALARM: {abortReason} ***");
                        break;
                    }

                    bool stopKey = false;
                    for (int w = 0; w < 10; w++)
                    {
                        if (Console.KeyAvailable)
                        {
                            ConsoleKeyInfo k = Console.ReadKey(intercept: true);
                            if (k.Key == ConsoleKey.Enter) { stopKey = true; break; }
                        }
                        Thread.Sleep(100);
                    }
                    if (stopKey) break;
                }
                csvLogger.Stop();

                // Immediate per-run lever restore (getter-as-source-of-truth)
                if (spec.DisableDynamicBoost)
                {
                    EcFlagWriteResult dynRest = writer.RestoreDynamicBoostToBaseline(0, reader);
                    Thread.Sleep(1000);
                    EcTelemetry postEc = reader.ReadSnapshot();
                    GpuTelemetry postGpu = nvml.ReadSnapshot();
                    Log($"Restore DynBoost ON: Success={dynRest.Success} Verified={dynRest.Verified} Getter={postEc.DynamicBoostStatus} GpuPL={postGpu.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W Msg={dynRest.Message}");
                    if (!dynRest.Success || !dynRest.Verified || postEc.DynamicBoostStatus != 0)
                        throw new InvalidOperationException($"Failed to restore Dynamic Boost baseline after Run {spec.RunNumber}!");
                    SaveOwnership(fixedOwned: true, dynOwned: false, gpuLocked: false);
                }
                else if (spec.LockMaxClockMHz.HasValue)
                {
                    GpuClockActionResult resetRes = GpuClockController.ResetGpuClocks(markerPath);
                    GpuClockStatus clkStatus = GpuClockController.ReadClockStatus(includePerfQuery: false);
                    Log($"Reset GPU Clocks: Success={resetRes.Success} Verified={resetRes.Verified} AppClocksActive={clkStatus.AppClocksSettingActive} Msg={resetRes.Message}");
                    if (!resetRes.Success || clkStatus.AppClocksSettingActive == true)
                        throw new InvalidOperationException($"Failed to reset GPU clocks after Run {spec.RunNumber}!");
                    SaveOwnership(fixedOwned: true, dynOwned: false, gpuLocked: false);
                }

                Console.Write($"Enter Average FPS for Run {spec.RunNumber} ({spec.DisplayName}) [blank to skip]: ");
                double? avgFps = ParseOptionalDouble(Console.ReadLine());
                Console.Write("Optional Min FPS [Enter to skip]: ");
                double? minFps = ParseOptionalDouble(Console.ReadLine());
                Console.Write("Optional Max FPS [Enter to skip]: ");
                double? maxFps = ParseOptionalDouble(Console.ReadLine());

                GpuSweepRunSummary sum = GpuSweepAnalyzer.AnalyzeRunCsv(spec, runCsv, avgFps, minFps, maxFps, aborted, abortReason);
                summaries.Add(sum);
                Log($"Run {spec.RunNumber} recorded: ActiveRows={sum.ActiveRows}/{sum.TotalRows} AvgFPS={sum.AvgFps?.ToString("F1") ?? "--"} AvgW={sum.AvgGpuPowerW?.ToString("F1") ?? "--"}W AvgClk={sum.AvgGpuClockMHz?.ToString("F0") ?? "--"}MHz GPU(EC/NV)={sum.AvgGpuEcTempC}/{sum.AvgGpuNvmlTempC}C Aborted={aborted}");

                if (aborted)
                {
                    Log($"Halting remaining sweep runs due to abort on Run {spec.RunNumber}: {abortReason}");
                    stopAll = true;
                }
            }

            completedCleanly = true;
            return 0;
        }
        catch (Exception ex)
        {
            Log($"SWEEP ABORTED: {ex.Message}");
            return 1;
        }
        finally
        {
            Log("--- Restoring baseline hardware state ---");
            if (curState.GpuClocksLocked || File.Exists(markerPath))
            {
                GpuClockActionResult r = GpuClockController.ResetGpuClocks(markerPath);
                Log($"Finally ResetGpuClocks: Success={r.Success} Verified={r.Verified} Msg={r.Message}");
            }
            if (curState.DynamicBoostOverrideOwned)
            {
                EcFlagWriteResult r = writer.RestoreDynamicBoostToBaseline(0, reader);
                Log($"Finally RestoreDynamicBoost(getter=0): Success={r.Success} Verified={r.Verified} Msg={r.Message}");
            }
            FanWriteResult relFan = writer.ReleaseFixedFans(reader);
            Log($"Finally ReleaseFixedFans: Success={relFan.Success} Verified={relFan.Verified} Msg={relFan.Message}");

            if (!relFan.Success || !relFan.Verified)
            {
                HardwareFailsafeRestorer.Restore(curState, statePath, new LiveFailsafeHardwareOps(reader, writer), msg => Log($"[FAILSAFE] {msg}"));
            }

            Thread.Sleep(1500);
            EcTelemetry endEc = reader.ReadSnapshot();
            GpuTelemetry endGpu = nvml.ReadSnapshot();
            Log($"Final Check: Fix={endEc.FixedFanStatus} Auto={endEc.AutoFanStatus} Step={endEc.StepFanStatus} NvTgt={endEc.NvThermalTarget} Dyn={endEc.DynamicBoostStatus} GpuPL={endGpu.EnforcedPowerLimitWatts?.ToString("F2") ?? "--"}W RPM={endEc.Fan1Rpm}/{endEc.Fan2Rpm}");

            hbTimer.Change(Timeout.Infinite, Timeout.Infinite);
            WatchdogProtocol.SaveState(statePath, curState with { CleanExit = true });
            try
            {
                if (!wdProc.HasExited)
                    wdProc.WaitForExit(2000);
            }
            catch { /* ignore */ }
            WatchdogProtocol.CleanupWatchdogFiles(statePath, hbPath);

            if (summaries.Count > 0)
            {
                string md = GpuSweepAnalyzer.FormatMarkdownReport(summaries);
                string mdPath = Path.Combine(sweepDir, "gpu-sweep-summary.md");
                string jsonPath = Path.Combine(sweepDir, "gpu-sweep-summary.json");
                File.WriteAllText(mdPath, md, new UTF8Encoding(false));
                File.WriteAllText(jsonPath, JsonSerializer.Serialize(summaries, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
                Console.WriteLine();
                Console.WriteLine(md);
                Log($"Saved sweep summary: {mdPath}");
            }
            Log($"Sweep finished (Clean={completedCleanly}). Session log: {sessionLogPath}");
        }
    }

    private static string? ResolveWatchdogExePath()
    {
        string local = Path.Combine(AppContext.BaseDirectory, "heimdall-failsafe.exe");
        if (File.Exists(local))
            return local;

        foreach (string cfg in new[] { "Release", "Debug" })
        {
            string sibling = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "Heimdall.Failsafe", "bin", cfg, "net8.0-windows", "heimdall-failsafe.exe"));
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
            Console.Error.WriteLine("Could not locate heimdall-failsafe.exe. Build the solution first.");
            return 1;
        }

        CpuCapConfig capCfg = AppSettingsStore.Load();
        var powerCtrl = new WindowsPowerController();
        bool onAc = powerCtrl.IsOnAcPower() ?? true;
        PlanEnsureResult ensure = powerCtrl.EnsureAndActivateManagedPlan(capCfg.BasePlanName);
        if (!ensure.Success)
        {
            Console.Error.WriteLine($"Failed to prepare Heimdall power plan: {ensure.Message}");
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
            Console.Error.WriteLine("Failed to start heimdall-failsafe.exe.");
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
            Console.Error.WriteLine("Could not locate heimdall-failsafe.exe. Build the solution first.");
            return 1;
        }

        CpuCapConfig cfg = AppSettingsStore.Load();
        var powerCtrl = new WindowsPowerController();
        PlanEnsureResult ensure = powerCtrl.EnsureAndActivateManagedPlan(cfg.BasePlanName);
        if (!ensure.Success)
        {
            Console.Error.WriteLine($"Failed to activate Heimdall plan: {ensure.Message}");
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
            Console.Error.WriteLine("Failed to launch heimdall-failsafe.exe.");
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
        PlanEnsureResult ensure = powerCtrl.EnsureAndActivateManagedPlan(requestedBase, forceReclone: true);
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
            Console.Error.WriteLine("Could not locate heimdall-failsafe.exe. Build the solution first.");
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
            Console.Error.WriteLine("Failed to launch heimdall-failsafe.exe.");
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

    private static int RunReplayLegacyGpu(string csvPath)
    {
        var cfg = new GovernorConfig();
        Console.WriteLine($"=== Legacy GPU Replay: {csvPath} ===");
        Console.WriteLine($"Thresholds (unchanged): GPU Warn>{cfg.GpuWarnC}C Clamp>{cfg.GpuClampC}C StepDown<{cfg.GpuStepDownC}C Arm={cfg.GpuPredictiveArmTempC}C Horizon={cfg.ProjectionHorizonSec}s Slope>={cfg.RisingSlopeThresholdCPerSec:F2}C/s");

        foreach (bool interp in new[] { false, true })
        {
            LegacyReplayReport rep = SessionAnalyzer.ReplayLegacyGpuCsv(csvPath, cfg, interpolateTo1Hz: interp);
            string cadenceLabel = interp ? "1 Hz linear interpolation" : $"Raw cadence (~{rep.MedianRawCadenceSec:F1}s)";
            Console.WriteLine();
            Console.WriteLine($"[{cadenceLabel}] Format={rep.Format} | RawRows={rep.RawSampleCount} | EvalRows={rep.EvaluatedSampleCount} | Duration={rep.DurationSeconds:F0}s | GPU={rep.GpuMinC}..{rep.GpuMaxC}C | PeakPower={rep.PeakPowerW?.ToString("F1") ?? "--"}W | PeakSlope={rep.PeakGpuSlopeCPerSec?.ToString("+0.00;-0.00;0.00") ?? "--"}C/s | Final={rep.FinalState}");
            if (rep.Transitions.Count == 0)
            {
                Console.WriteLine("  No governor transitions fired.");
            }
            else
            {
                foreach (LegacyReplayTransition t in rep.Transitions)
                {
                    string slp = t.GpuSlopeCPerSec.HasValue ? t.GpuSlopeCPerSec.Value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : "--";
                    string filt = t.GpuFilteredC.HasValue ? t.GpuFilteredC.Value.ToString("F1", CultureInfo.InvariantCulture) : "--";
                    string proj = t.GpuProjectedC.HasValue ? t.GpuProjectedC.Value.ToString("F1", CultureInfo.InvariantCulture) : "--";
                    Console.WriteLine($"  {t.TimestampLocal:HH:mm:ss} | {t.Transition} | {t.Action} | GPU raw={t.GpuTempC}C filt={filt}C slp={slp}C/s p{cfg.ProjectionHorizonSec}={proj}C pwr={t.PowerWatts?.ToString("F1") ?? "--"}W | {t.Reason}");
                }
            }
        }
        return 0;
    }

    private static int RunAnalyzeSession(string csvPath, string? hwinfoCsv, bool replayGovernor, bool ignoreHwinfo)
    {
        SessionSummaryReport rep = SessionAnalyzer.AnalyzeCsv(csvPath, new GovernorConfig(), hwinfoCsv, replayGovernor, ignoreHwinfo);
        var (mdPath, jsonPath) = SessionAnalyzer.SaveReport(rep);
        Console.WriteLine(SessionAnalyzer.FormatMarkdownReport(rep));
        Console.WriteLine($"Saved Markdown summary: {mdPath}");
        Console.WriteLine($"Saved JSON summary    : {jsonPath}");
        return 0;
    }

    private static int RunProbeGpuBoost()
    {
        GpuProbeReport rep = CudaLightProbe.RunLightActivityAndSample(durationMs: 2500, maxSafeTempC: 65);
        Console.WriteLine($"ProbeSuccess={rep.Success} Samples={rep.SampleCount} MinSmMHz={rep.MinSmMHz} MaxSmMHz={rep.MaxSmMHz} AvgSmMHz={rep.AvgSmMHz:F1} PeakTempC={rep.PeakTempC} PeakPowerW={rep.PeakPowerW:F1} AbortedForTemp={rep.AbortedForTemp} Error={rep.Error}");
        return rep.Success ? 0 : 1;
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
        Console.WriteLine("heimdallctl -- Heimdall Monitor, Governor [Log-Only], Battery, Fan & CPU Plan Control (Stage 3b)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  heimdallctl --once [--no-nvml]");
        Console.WriteLine("  heimdallctl --cli [--interval <ms>] [--cpu-cutoff <C>] [--gpu-cutoff <C>] [--log <path>] [--no-nvml]");
        Console.WriteLine("  heimdallctl --diff [--interval <ms>] [--log <path>] [--no-nvml]");
        Console.WriteLine("  heimdallctl --governor [--interval <ms>] [--cpu-warn <C>] [--cpu-clamp <C>] [--cpu-stepdown <C>] [--gpu-warn <C>] [--gpu-clamp <C>] [--gpu-stepdown <C>] [--log <path>] [--csv <path>] [--no-nvml]");
        Console.WriteLine("  heimdallctl --test-fan-watchdog [--duty <57..229>]");
        Console.WriteLine("  heimdallctl --test-ec-watchdog --target <nvthermal|autofan|stepfan|dynamicboost|aiboost>");
        Console.WriteLine("  heimdallctl --probe-wmi-coupling");
        Console.WriteLine("  heimdallctl --restore-dynamic-boost");
        Console.WriteLine("  heimdallctl --gpu-sweep");
        Console.WriteLine("  heimdallctl --verify-cpu-caps");
        Console.WriteLine("  heimdallctl --test-power-watchdog");
        Console.WriteLine("  heimdallctl --reclone-plan [--base-plan \"<name>\"]");
        Console.WriteLine("  heimdallctl --verify-gpu-lock [--max-clock <210..600>]");
        Console.WriteLine("  heimdallctl --test-gpu-watchdog [--max-clock <210..600>]");
        Console.WriteLine("  heimdallctl --test-gpu-power-limit [--watts <45..140>]");
        Console.WriteLine("  heimdallctl --check-stale-gpu-lock");
        Console.WriteLine("  heimdallctl --probe-gpu-boost");
        Console.WriteLine("  heimdallctl --sample-cpu-temp [--samples <1..30>] [--no-nvml]");
        Console.WriteLine("  heimdallctl --analyze-session <telemetry.csv> [--hwinfo-csv <hwinfo.csv>] [--replay-governor] [--no-hwinfo]");
        Console.WriteLine("  heimdallctl --replay-legacy-gpu <legacy-gpu.csv>");
        Console.WriteLine("  heimdallctl --list-hwinfo-temps");
        Console.WriteLine("  heimdallctl --check-crash");
        Console.WriteLine("  heimdallctl --set-charge-limit <50..95>");
        Console.WriteLine("  heimdallctl --set-charge-full");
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
