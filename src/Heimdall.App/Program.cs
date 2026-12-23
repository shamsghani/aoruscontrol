using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Heimdall.Core.Hardware;
using Heimdall.Core.Models;
using Heimdall.Core.Services;

namespace Heimdall.App;

public static class Program
{
    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessShutdownParameters(uint dwLevel, uint dwFlags);

    [STAThread]
    public static int Main(string[] args)
    {
        // Shutdown before heimdall-failsafe (0x200) so clean exit runs first during OS shutdown.
        _ = SetProcessShutdownParameters(0x300, 0);

        bool startMinimized = args.Any(a => a.Equals("--start-minimized", StringComparison.OrdinalIgnoreCase));
        bool noElevate = args.Any(a => a.Equals("--no-elevate", StringComparison.OrdinalIgnoreCase));
        string[] filteredArgs = args.Where(a =>
            !a.Equals("--ui-swiss", StringComparison.OrdinalIgnoreCase) &&
            !a.Equals("--start-minimized", StringComparison.OrdinalIgnoreCase) &&
            !a.Equals("--no-elevate", StringComparison.OrdinalIgnoreCase)).ToArray();

        if (TryHandleTestHarnessArgs(filteredArgs, out bool testHarnessEnabled, out string? testControlPath, out int rejectionExitCode))
        {
            if (rejectionExitCode != 0)
                return rejectionExitCode;

            var testApp = new App();
            testApp.InitializeComponent();
            var testWindow = new SwissBlueprintWindow(testHarnessEnabled: testHarnessEnabled, testControlPath: testControlPath);
            testApp.MainWindow = testWindow;
            testWindow.Show();
            return testApp.Run();
        }

        if (filteredArgs.Length == 2 && filteredArgs[0].Equals("--ui-swiss-preview", StringComparison.OrdinalIgnoreCase))
        {
            var previewPayload = Services.SwissBlueprintPreview.Build(filteredArgs[1]);
            var previewApp = new App();
            previewApp.InitializeComponent();
            var previewWindow = new SwissBlueprintWindow(previewPayload);
            previewApp.MainWindow = previewWindow;
            previewWindow.Show();
            return previewApp.Run();
        }

        if (filteredArgs.Length > 0)
        {
            if (!Console.IsOutputRedirected)
            {
                if (!AttachConsole(AttachParentProcess))
                    AllocConsole();
            }

            return RunCli(filteredArgs);
        }

        if (!noElevate && !IsAdministrator())
        {
            if (TryRelaunchElevated(startMinimized))
                return 0;
        }

        var app = new App();
        app.InitializeComponent();
        SwissBlueprintWindow? window = null;
        if (!Services.SingleInstanceGuard.TryAcquirePrimary(
                () => app.Dispatcher.BeginInvoke(() => window?.RestoreFromTrayPublic()),
                out Services.SingleInstanceGuard? singleGuard))
        {
            return 0;
        }

        using (singleGuard)
        {
            window = new SwissBlueprintWindow();
            app.MainWindow = window;
            if (startMinimized)
                window.InitializeForHiddenStart();
            else
                window.Show();
            return app.Run();
        }
    }

    private static bool TryHandleTestHarnessArgs(
        string[] args,
        out bool testHarnessEnabled,
        out string? testControlPath,
        out int exitCode)
    {
        testHarnessEnabled = false;
        testControlPath = null;
        exitCode = 0;

        bool hasEnableFlag = false;
        bool hasControlFlag = false;
        string? rawControlPath = null;

        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--enable-test-harness", StringComparison.OrdinalIgnoreCase))
            {
                hasEnableFlag = true;
            }
            else if (args[i].Equals("--test-control", StringComparison.OrdinalIgnoreCase))
            {
                hasControlFlag = true;
                if (i + 1 < args.Length)
                    rawControlPath = args[++i];
            }
        }

        if (!hasEnableFlag && !hasControlFlag)
            return false;

        if (!hasEnableFlag || !hasControlFlag || string.IsNullOrWhiteSpace(rawControlPath) || args.Length != 3)
        {
            LogTestHarnessRejection("Test harness rejected: requires BOTH '--enable-test-harness' and '--test-control <admin-only-path>' with no extra arguments.");
            exitCode = 2;
            return true;
        }

        if (!TestHarnessSecurity.TryValidateAdminOnlyCommandPath(rawControlPath, IsAdministrator(), out string err))
        {
            LogTestHarnessRejection(err);
            exitCode = 2;
            return true;
        }

        testHarnessEnabled = true;
        testControlPath = Path.GetFullPath(rawControlPath);
        return true;
    }

    private static void LogTestHarnessRejection(string reason)
    {
        try
        {
            string logsDir = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logsDir);
            string logPath = Path.Combine(logsDir, "test-harness-rejected.log");
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {reason}{Environment.NewLine}", new UTF8Encoding(false));
        }
        catch { /* best-effort */ }

        try { Console.Error.WriteLine(reason); } catch { /* ignore */ }
    }

    private static bool TryRelaunchElevated(bool startMinimized)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            return false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = startMinimized ? "--start-minimized" : string.Empty,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            return true;
        }
        catch (Win32Exception)
        {
            // User declined UAC (1223) or elevation unavailable — fall back cleanly to Read-Only mode.
            return false;
        }
    }

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static int RunCli(string[] args)
    {
        bool once = false;
        bool cli = false;
        bool noNvml = false;
        int intervalMs = 1000;
        int cpuCutoff = 92;
        int gpuCutoff = 85;
        string? logPath = null;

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
                case "--no-nvml":
                    noNvml = true;
                    break;
                case "--interval" when i + 1 < args.Length && int.TryParse(args[++i], out int ms):
                    intervalMs = Math.Clamp(ms, 250, 60000);
                    break;
                case "--cpu-cutoff" when i + 1 < args.Length && int.TryParse(args[++i], out int cc):
                    cpuCutoff = Math.Clamp(cc, 50, 110);
                    break;
                case "--gpu-cutoff" when i + 1 < args.Length && int.TryParse(args[++i], out int gc):
                    gpuCutoff = Math.Clamp(gc, 50, 100);
                    break;
                case "--log" when i + 1 < args.Length:
                    logPath = args[++i];
                    break;
                default:
                    Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                    PrintHelp();
                    return 2;
            }
        }

        if (!once && !cli)
        {
            PrintHelp();
            return 2;
        }

        using var wmi = new GigabyteWmiReader();
        using var nvml = noNvml ? null : new NvmlReader();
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
            TelemetrySnapshot snap = Capture(wmi, nvml, powerReader, guard);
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

        Console.WriteLine($"Heimdall Read-Only Monitor | Admin={IsAdministrator()} | Interval={intervalMs}ms | Cutoffs: CPU>={cpuCutoff}C GPU>={gpuCutoff}C");
        Console.WriteLine("Press Ctrl+C to stop.");
        Console.WriteLine("Time     | CPU  | GPU(EC/NV) | Power/Lim    | Clock   | Fans RPM    | Mode         | Guard");
        Console.WriteLine(new string('-', 98));

        while (!cts.Token.IsCancellationRequested)
        {
            TelemetrySnapshot snap = Capture(wmi, nvml, powerReader, guard);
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

    private static TelemetrySnapshot Capture(
        GigabyteWmiReader wmi,
        NvmlReader? nvml,
        WindowsPowerReader powerReader,
        ThermalGuard guard)
    {
        EcTelemetry ec = wmi.ReadSnapshot();
        GpuTelemetry gpu = nvml?.ReadSnapshot() ?? new GpuTelemetry { IsAvailable = false, Error = "NVML disabled (--no-nvml)" };
        PowerPlanTelemetry power = powerReader.ReadSnapshot();
        var (state, msg) = guard.Evaluate(ec, gpu);

        return new TelemetrySnapshot
        {
            TimestampUtc = DateTime.UtcNow,
            TimestampLocal = DateTime.Now,
            Ec = ec,
            Gpu = gpu,
            Power = power,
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
            Console.WriteLine($"  CPU / GPU  : {s.Ec.CpuTempC} C / {s.Ec.GpuTempC} C  (Thermal1/2/3={s.Ec.Thermal1C}/{s.Ec.Thermal2C}/{s.Ec.Thermal3C})");
            Console.WriteLine($"  Fans       : Fan1={s.Ec.Fan1Rpm} RPM (duty {s.Ec.CpuFanDutyRaw}/229, {s.Ec.CpuFanDutyPct}%), Fan2={s.Ec.Fan2Rpm} RPM (duty {s.Ec.GpuFanDutyRaw}/229, {s.Ec.GpuFanDutyPct}%)");
            Console.WriteLine($"  Fan Mode   : {s.Ec.InferredFanMode} (Auto={s.Ec.AutoFanStatus}, Fixed={s.Ec.FixedFanStatus}, Step={s.Ec.StepFanStatus}, NvThermalTarget={s.Ec.NvThermalTarget})");
            Console.WriteLine($"  GPU Flags  : DynBoost={s.Ec.DynamicBoostStatus}, Whisper={s.Ec.WhisperMode}, AIBoost={s.Ec.AiBoostStatus}, Turbo={s.Ec.TurboMode}");
            Console.WriteLine($"  Battery    : RSOC={s.Ec.BatteryRsoc}%, ChargeStop={s.Ec.ChargeStop}%, Policy={s.Ec.ChargePolicy}, Health={s.Ec.BatteryHealth}, PD={s.Ec.PdChargeIn}");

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
            Console.WriteLine($"  Power/Lim  : {s.Gpu.PowerWatts:F2} W / {s.Gpu.EnforcedPowerLimitWatts:F2} W");
            Console.WriteLine($"  Clocks     : Core {s.Gpu.GraphicsClockMHz} MHz | Mem {s.Gpu.MemoryClockMHz} MHz | P{s.Gpu.PState}");
            Console.WriteLine($"  Throttle   : {s.Gpu.ThrottleReasonsSummary} ({s.Gpu.ThrottleReasonsHex})");
        }

        Console.WriteLine();
        Console.WriteLine("[Windows Power]");
        string acText = s.Power.OnAcPower.HasValue ? (s.Power.OnAcPower.Value ? "AC" : "Battery") : "Unknown";
        Console.WriteLine($"  Power/Batt : {acText} ({s.Power.BatteryPercent}%)");
        Console.WriteLine($"  Plan       : {s.Power.ActivePlanName} ({s.Power.ActivePlanGuid})");
        Console.WriteLine($"  Freq Caps  : P-core={s.Power.PcoreMaxFreqMHz} MHz | E-core={s.Power.EcoreMaxFreqMHz} MHz");
        Console.WriteLine();
        Console.WriteLine($"[Thermal Guard] {s.GuardState}: {s.GuardMessage}");
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Heimdall.App -- Read-Only Monitor & Logger (Phase 1)");
        Console.WriteLine("Usage:");
        Console.WriteLine("  Heimdall.App.exe                 Launch Swiss Blueprint dashboard + system tray");
        Console.WriteLine("  Heimdall.App.exe --once          Print a single read-only snapshot and exit");
        Console.WriteLine("  Heimdall.App.exe --cli [opts]    Stream live telemetry in the console");
        Console.WriteLine("Options:");
        Console.WriteLine("  --interval <ms>      Poll interval in ms (default 1000)");
        Console.WriteLine("  --cpu-cutoff <C>     CPU thermal cutoff alert in C (default 92)");
        Console.WriteLine("  --gpu-cutoff <C>     GPU thermal cutoff alert in C (default 85)");
        Console.WriteLine("  --log <path>         Append telemetry rows to a UTF-8 CSV file");
        Console.WriteLine("  --no-elevate         Skip automatic UAC prompt and stay read-only");
        Console.WriteLine("  --no-nvml            Skip NVML GPU polling");
    }
}
