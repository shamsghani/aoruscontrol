using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using AorusControl.Core.Hardware;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.Watchdog;

internal static class Program
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessShutdownParameters(uint dwLevel, uint dwFlags);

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

        // Shutdown after AorusControl.App (0x300) so the app has time to exit cleanly
        // and restore overrides before the watchdog tears down during OS shutdown.
        _ = SetProcessShutdownParameters(0x200, 0);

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

        Process? parentProc = TryOpenParentProcess(parentPid.Value, Log);
        PowerEventListener? powerEventListener = null;
        try
        {
            Log($"Watchdog started (PID={Environment.ProcessId}) watching ParentPID={parentPid.Value}, Timeout={timeoutMs}ms");
            Log($"State={statePath} | Heartbeat={heartbeatPath}");

            string? triggerReason = null;
            bool loggedWin32Warning = false;
            DateTime lastAliveLogUtc = DateTime.UtcNow;
            DateTime prevLoopUtc = DateTime.UtcNow;
            long resumeGraceUntilUtcTicks = DateTime.MinValue.Ticks;
            WatchdogState? lastValidState = null;
            int suspendGraceMs = Math.Max(timeoutMs + 5000, 12000);

            try
            {
                powerEventListener = new PowerEventListener();
                powerEventListener.SystemSuspended += src =>
                {
                    long until = DateTime.UtcNow.AddMilliseconds(suspendGraceMs).Ticks;
                    Interlocked.Exchange(ref resumeGraceUntilUtcTicks, until);
                    Log($"[SUSPEND_NOTIFY] {src}; extending heartbeat grace by {suspendGraceMs}ms.");
                };
                powerEventListener.SystemResumed += src =>
                {
                    long until = DateTime.UtcNow.AddMilliseconds(suspendGraceMs).Ticks;
                    Interlocked.Exchange(ref resumeGraceUntilUtcTicks, until);
                    Log($"[RESUME_NOTIFY] {src}; extending heartbeat grace by {suspendGraceMs}ms.");
                };
                if (!powerEventListener.IsRegistered)
                    Log($"[POWER_EVENTS] PowerEventListener partial/unregistered: {powerEventListener.RegistrationError}");
            }
            catch (Exception ex)
            {
                Log($"[POWER_EVENTS] Failed to register PowerEventListener (continuing with wall-clock fallback): {ex.Message}");
            }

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
                    long candidateTicks = loopNowUtc.AddMilliseconds(graceMs).Ticks;
                    long existingTicks = Interlocked.Read(ref resumeGraceUntilUtcTicks);
                    if (candidateTicks > existingTicks)
                        Interlocked.Exchange(ref resumeGraceUntilUtcTicks, candidateTicks);
                    Log($"[RESUME] Detected OS thread stall of {loopGapMs:F0}ms; granting {graceMs}ms heartbeat grace.");
                }

                WatchdogState? state = WatchdogProtocol.LoadState(statePath);
                if (state != null)
                    lastValidState = state;

                if (state is { CleanExit: true })
                {
                    Log("Parent marked CleanExit=true. Watchdog exiting cleanly without override restore.");
                    return 0;
                }

                if (HasParentExited(parentProc, parentPid.Value, ref loggedWin32Warning, Log))
                {
                    triggerReason = $"PARENT_EXITED_UNCLEAN (PID={parentPid.Value})";
                    break;
                }

                if (loopNowUtc.Ticks >= Interlocked.Read(ref resumeGraceUntilUtcTicks) &&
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
            WatchdogState? lastState = WatchdogProtocol.LoadState(statePath) ?? lastValidState;
            if (lastState is { CleanExit: true })
            {
                Log("Parent marked CleanExit=true on final check. Watchdog exiting cleanly without override restore.");
                return 0;
            }

            bool isHeartbeatTimeout = triggerReason != null && triggerReason.StartsWith("PARENT_HEARTBEAT_TIMEOUT", StringComparison.Ordinal);
            WatchdogState signaled = (lastState ?? new WatchdogState { ParentPid = parentPid.Value, CreatedUtc = DateTime.UtcNow }) with
            {
                WatchdogTriggered = true,
                RecoveryCompleted = false
            };
            WatchdogProtocol.SaveState(statePath, signaled);
            if (lastState != null)
                lastState = signaled;

            using var reader = new GigabyteWmiReader();
            using var writer = new GigabyteWmiWriter();

            EcTelemetry before = reader.ReadSnapshot();
            Log($"Before restore: IsAvail={before.IsAvailable} FixedFan={before.FixedFanStatus} FixedSpeed={before.FixedFanSpeed} AutoFan={before.AutoFanStatus} StepFan={before.StepFanStatus} NvTgt={before.NvThermalTarget} DynBoost={before.DynamicBoostStatus} AiBoost={before.AiBoostStatus} CpuDuty={before.CpuFanDutyRaw} GpuDuty={before.GpuFanDutyRaw} RPM={before.Fan1Rpm}/{before.Fan2Rpm}");

            FailsafeRestoreResult restoreRes = EcWriteMutex.RunWithBoundedRestoreLock(
                EcWriteMutex.DefaultGlobalMutexName,
                EcWriteMutex.DefaultWatchdogWaitMs,
                Log,
                outcome =>
                {
                    Log($"[EC_MUTEX] Restore lock outcome: {outcome}");
                    return HardwareFailsafeRestorer.Restore(
                        lastState,
                        statePath,
                        new LiveFailsafeHardwareOps(reader, writer),
                        Log);
                });

            if (restoreRes.AllSucceeded)
            {
                WatchdogProtocol.SaveState(statePath, signaled with { WatchdogTriggered = true, RecoveryCompleted = true });
            }

            Thread.Sleep(isHeartbeatTimeout ? 500 : 3000);
            EcTelemetry after = reader.ReadSnapshot();
            Log($"After restore: IsAvail={after.IsAvailable} FixedFan={after.FixedFanStatus} FixedSpeed={after.FixedFanSpeed} AutoFan={after.AutoFanStatus} StepFan={after.StepFanStatus} NvTgt={after.NvThermalTarget} DynBoost={after.DynamicBoostStatus} AiBoost={after.AiBoostStatus} CpuDuty={after.CpuFanDutyRaw} GpuDuty={after.GpuFanDutyRaw} RPM={after.Fan1Rpm}/{after.Fan2Rpm}");

            return restoreRes.AllSucceeded ? 0 : 1;
        }
        catch (Exception ex)
        {
            Log($"FATAL EXCEPTION: {ex}");
            try
            {
                using var reader = new GigabyteWmiReader();
                using var writer = new GigabyteWmiWriter();
                WatchdogState? lastState = WatchdogProtocol.LoadState(statePath);
                FailsafeRestoreResult failSafeRes = EcWriteMutex.RunWithBoundedRestoreLock(
                    EcWriteMutex.DefaultGlobalMutexName,
                    EcWriteMutex.DefaultWatchdogWaitMs,
                    Log,
                    outcome =>
                    {
                        Log($"[EC_MUTEX] Fatal fail-safe lock outcome: {outcome}");
                        return HardwareFailsafeRestorer.Restore(
                            lastState,
                            statePath,
                            new LiveFailsafeHardwareOps(reader, writer),
                            Log);
                    });
                Log($"Fail-safe restore completed: AllSucceeded={failSafeRes.AllSucceeded}");
            }
            catch (Exception inner)
            {
                Log($"Fail-safe restore also failed: {inner.Message}");
            }
            return 1;
        }
        finally
        {
            powerEventListener?.Dispose();
            parentProc?.Dispose();
        }
    }

    private static Process? TryOpenParentProcess(int pid, Action<string> log)
    {
        try
        {
            return Process.GetProcessById(pid);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return null;
        }
        catch (Win32Exception ex)
        {
            log($"Win32Exception opening ParentPID={pid}: {ex.Message} (falling back to polling/heartbeat)");
            return null;
        }
    }

    private static bool HasParentExited(Process? parentProc, int pid, ref bool loggedWin32Warning, Action<string> log)
    {
        if (parentProc != null)
        {
            try
            {
                return parentProc.HasExited;
            }
            catch (Win32Exception ex)
            {
                if (!loggedWin32Warning)
                {
                    loggedWin32Warning = true;
                    log($"Win32Exception inspecting handle for PID={pid}: {ex.Message} (falling back to heartbeat timeout)");
                }
                return false;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }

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
