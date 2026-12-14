using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using AorusControl.Core.Hardware;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.Watchdog;

internal static class Program
{
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args.Any(a => a is "--help" or "-h"))
        {
            PrintHelp();
            return 0;
        }

        int? parentPid = null;
        string? statePath = null;
        string? heartbeatPath = null;
        string? logPath = null;
        int timeoutMs = 5000;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--parent-pid" when i + 1 < args.Length && int.TryParse(args[++i], out int pid):
                    parentPid = pid;
                    break;
                case "--state" when i + 1 < args.Length:
                    statePath = args[++i];
                    break;
                case "--heartbeat" when i + 1 < args.Length:
                    heartbeatPath = args[++i];
                    break;
                case "--log" when i + 1 < args.Length:
                    logPath = args[++i];
                    break;
                case "--timeout-ms" when i + 1 < args.Length && int.TryParse(args[++i], out int tms):
                    timeoutMs = Math.Clamp(tms, 1000, 60000);
                    break;
                default:
                    Console.Error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                    PrintHelp();
                    return 2;
            }
        }

        if (!parentPid.HasValue || string.IsNullOrWhiteSpace(statePath) || string.IsNullOrWhiteSpace(heartbeatPath))
        {
            Console.Error.WriteLine("Missing required arguments: --parent-pid, --state, and --heartbeat are required.");
            PrintHelp();
            return 2;
        }

        bool hasExplicitLog = !string.IsNullOrWhiteSpace(logPath);
        string resolvedLog = hasExplicitLog
            ? logPath!
            : Path.Combine(AppContext.BaseDirectory, "logs", $"watchdog-{DateTime.Now:yyyyMMdd-HHmmss}.log");

        string? logDir = Path.GetDirectoryName(resolvedLog);
        if (!string.IsNullOrWhiteSpace(logDir))
            Directory.CreateDirectory(logDir);

        using var fs = new FileStream(resolvedLog, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
        using var log = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        void Log(string msg)
        {
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {msg}";
            if (!hasExplicitLog)
            {
                try { Console.WriteLine(line); } catch { /* ignore detached console */ }
            }
            log.WriteLine(line);
            log.Flush();
        }

        try
        {
            Log($"Watchdog started (PID={Environment.ProcessId}) watching ParentPID={parentPid.Value}, Timeout={timeoutMs}ms");
            Log($"State={statePath} | Heartbeat={heartbeatPath}");

            string? triggerReason = null;
            bool loggedWin32Warning = false;
            DateTime lastAliveLogUtc = DateTime.UtcNow;
            DateTime prevLoopUtc = DateTime.UtcNow;
            DateTime resumeGraceUntilUtc = DateTime.MinValue;

            while (true)
            {
                DateTime loopNowUtc = DateTime.UtcNow;
                double loopGapMs = (loopNowUtc - prevLoopUtc).TotalMilliseconds;
                prevLoopUtc = loopNowUtc;
                if (loopGapMs > 2500)
                {
                    // System sleep/Modern Standby stalled all threads together; grant parent a wake grace window
                    // while still catching actual process exit immediately.
                    int graceMs = Math.Max(timeoutMs + 3000, 8000);
                    resumeGraceUntilUtc = loopNowUtc.AddMilliseconds(graceMs);
                    Log($"[RESUME] Detected OS thread stall of {loopGapMs:F0}ms; granting {graceMs}ms heartbeat grace.");
                }

                WatchdogState? state = WatchdogProtocol.LoadState(statePath);
                if (state is { CleanExit: true })
                {
                    Log("Parent marked CleanExit=true. Watchdog exiting cleanly without override restore.");
                    return 0;
                }

                if (HasProcessExited(parentPid.Value, ref loggedWin32Warning, Log))
                {
                    triggerReason = $"PARENT_EXITED_UNCLEAN (PID={parentPid.Value})";
                    break;
                }

                if (loopNowUtc >= resumeGraceUntilUtc &&
                    WatchdogProtocol.IsHeartbeatStale(heartbeatPath, loopNowUtc, timeoutMs))
                {
                    triggerReason = $"PARENT_HEARTBEAT_TIMEOUT (>{timeoutMs}ms)";
                    break;
                }

                if ((loopNowUtc - lastAliveLogUtc).TotalSeconds >= 10)
                {
                    lastAliveLogUtc = loopNowUtc;
                    Log($"[ALIVE] ParentPID={parentPid.Value} heartbeat healthy.");
                }

                Thread.Sleep(250);
            }

            Log($"TRIGGERED: {triggerReason}");
            WatchdogState? lastState = WatchdogProtocol.LoadState(statePath);

            using var reader = new GigabyteWmiReader();
            using var writer = new GigabyteWmiWriter();

            EcTelemetry before = reader.ReadSnapshot();
            Log($"Before restore: IsAvail={before.IsAvailable} FixedFan={before.FixedFanStatus} FixedSpeed={before.FixedFanSpeed} CpuDuty={before.CpuFanDutyRaw} GpuDuty={before.GpuFanDutyRaw} RPM={before.Fan1Rpm}/{before.Fan2Rpm}");

            FanWriteResult res = writer.ReleaseFixedFans(reader);
            Log($"ReleaseFixedFans: Success={res.Success} Verified={res.Verified} Msg={res.Message}");

            bool planOk = RestoreOriginalPowerPlan(lastState, Log);
            bool gpuOk = ResetGpuClocksIfNeeded(lastState, statePath, Log);

            Thread.Sleep(3000);
            EcTelemetry after = reader.ReadSnapshot();
            Log($"After restore (+3s): IsAvail={after.IsAvailable} FixedFan={after.FixedFanStatus} FixedSpeed={after.FixedFanSpeed} CpuDuty={after.CpuFanDutyRaw} GpuDuty={after.GpuFanDutyRaw} RPM={after.Fan1Rpm}/{after.Fan2Rpm}");

            return (res.Success && res.Verified && planOk && gpuOk) ? 0 : 1;
        }
        catch (Exception ex)
        {
            Log($"FATAL EXCEPTION: {ex}");
            try
            {
                using var reader = new GigabyteWmiReader();
                using var writer = new GigabyteWmiWriter();
                FanWriteResult failSafe = writer.ReleaseFixedFans(reader);
                Log($"Fail-safe ReleaseFixedFans: Success={failSafe.Success} Verified={failSafe.Verified} Msg={failSafe.Message}");
                WatchdogState? lastState = WatchdogProtocol.LoadState(statePath);
                _ = RestoreOriginalPowerPlan(lastState, Log);
                _ = ResetGpuClocksIfNeeded(lastState, statePath, Log);
            }
            catch (Exception inner)
            {
                Log($"Fail-safe restore also failed: {inner.Message}");
            }
            return 1;
        }
    }

    private static bool RestoreOriginalPowerPlan(WatchdogState? state, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(state?.OriginalPowerPlanGuid))
            return true;

        if (!Guid.TryParse(state.OriginalPowerPlanGuid, out Guid origGuid))
        {
            log($"RestorePowerPlan: invalid GUID '{state.OriginalPowerPlanGuid}'");
            return false;
        }

        var powerCtrl = new WindowsPowerController();
        if (powerCtrl.GetActivePlan(out Guid beforeGuid, out string beforeName))
            log($"PowerPlan before restore: '{beforeName}' ({beforeGuid})");

        bool ok = WindowsPowerController.RestorePlan(origGuid, out string msg);
        log($"RestorePowerPlan: Success={ok} Msg={msg}");
        return ok;
    }

    private static bool ResetGpuClocksIfNeeded(WatchdogState? state, string statePath, Action<string> log)
    {
        string? stateDir = Path.GetDirectoryName(statePath);
        string stateDirMarker = !string.IsNullOrEmpty(stateDir)
            ? Path.Combine(stateDir, "gpu-clock-lock.marker")
            : GpuClockController.GetDefaultMarkerPath();
        string defaultMarker = GpuClockController.GetDefaultMarkerPath();

        string? markerToClear = File.Exists(stateDirMarker)
            ? stateDirMarker
            : (File.Exists(defaultMarker) ? defaultMarker : null);
        GpuLockMarker? markerData = markerToClear != null ? GpuClockController.LoadMarker(markerToClear) : null;
        int? origPowerLimit = state?.OriginalGpuPowerLimitWatts ?? markerData?.OriginalPowerLimitWatts;

        if (state is not { GpuClocksLocked: true } && markerToClear == null && !origPowerLimit.HasValue)
            return true;

        GpuClockStatus before = GpuClockController.ReadClockStatus();
        log($"GPU before reset: Success={before.Success} SM={before.CurrentSmMHz} MHz MaxSM={before.MaxSmMHz} MHz PState={before.PState} PowerLimit={before.PowerLimitW}W Enforced={before.EnforcedPowerLimitW}W AppClocksActive={before.AppClocksSettingActive}");

        bool overallOk = true;
        if (state is { GpuClocksLocked: true } || markerData is { MaxMHz: > 0 })
        {
            GpuClockActionResult reset = GpuClockController.ResetGpuClocks(markerToClear ?? stateDirMarker);
            log($"ResetGpuClocks: Success={reset.Success} Verified={reset.Verified} Msg={reset.Message}");
            overallOk &= reset.Success;
        }

        if (origPowerLimit.HasValue)
        {
            GpuClockActionResult plRestore = GpuClockController.RestoreGpuPowerLimit(origPowerLimit.Value, markerToClear ?? stateDirMarker);
            log($"RestoreGpuPowerLimit: Success={plRestore.Success} Verified={plRestore.Verified} Msg={plRestore.Message}");
            overallOk &= plRestore.Success;
        }

        if (markerToClear != null)
            GpuClockController.DeleteMarker(markerToClear);
        if (File.Exists(defaultMarker))
            GpuClockController.DeleteMarker(defaultMarker);

        return overallOk;
    }

    private static bool HasProcessExited(int pid, ref bool loggedWin32Warning, Action<string> log)
    {
        try
        {
            using Process p = Process.GetProcessById(pid);
            return p.HasExited;
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
        catch (Win32Exception ex)
        {
            if (!loggedWin32Warning)
            {
                loggedWin32Warning = true;
                log($"Win32Exception inspecting PID={pid}: {ex.Message} (falling back to heartbeat timeout)");
            }
            return false;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("aorus-watchdog -- Standalone safety failsafe for AorusControl");
        Console.WriteLine("Usage:");
        Console.WriteLine("  aorus-watchdog --parent-pid <pid> --state <path> --heartbeat <path> [--timeout-ms 5000] [--log <path>]");
    }
}
