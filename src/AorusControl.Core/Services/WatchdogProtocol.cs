using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;

using AorusControl.Core.Hardware;

namespace AorusControl.Core.Services;

public sealed record WatchdogState
{
    public int ParentPid { get; init; }
    public DateTime? ParentStartTimeUtc { get; init; }
    public DateTime CreatedUtc { get; init; }
    public bool CleanExit { get; init; }
    public bool WatchdogTriggered { get; init; }
    public bool RecoveryCompleted { get; init; }
    public int BaselineFixedFanStatus { get; init; }
    public int BaselineAutoFanStatus { get; init; }
    public int BaselineStepFanStatus { get; init; }
    public int BaselineNvThermalTarget { get; init; }
    public int BaselineDynamicBoostStatus { get; init; }
    public int BaselineAiBoostStatus { get; init; }
    public bool FixedFanOverrideOwned { get; init; }
    public bool AutoFanOverrideOwned { get; init; }
    public bool StepFanOverrideOwned { get; init; }
    public bool NvThermalTargetOverrideOwned { get; init; }
    public bool DynamicBoostOverrideOwned { get; init; }
    public bool AiBoostOverrideOwned { get; init; }
    public string? OriginalPowerPlanGuid { get; init; }
    public string? PausedAutoPowerPlanPath { get; init; }
    public bool GpuClocksLocked { get; init; }
    public int? OriginalGpuPowerLimitWatts { get; init; }
    // Stage 7 readiness fields
    public string? ManagedPlanGuid { get; init; }
    public bool CpuClampActive { get; init; }
    public CpuFreqCapProfile? NormalAcCaps { get; init; }
    public CpuFreqCapProfile? NormalDcCaps { get; init; }
}

/// <summary>
/// File-based state and heartbeat helpers shared between AorusControl and aorus-watchdog.exe.
/// </summary>
public static class WatchdogProtocol
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static void SaveState(string path, WatchdogState state)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(state, JsonOptions);
        byte[] bytes = new UTF8Encoding(false).GetBytes(json);
        string tmp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        string bakPath = path + ".bak";
        string bakTmp = $"{bakPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        bool savedPrimary = false;

        try
        {
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try
                {
                    WriteBytesDurable(tmp, bytes);
                    File.Move(tmp, path, overwrite: true);
                    savedPrimary = true;
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 9)
                {
                    Thread.Sleep(25);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    break;
                }
            }

            if (!savedPrimary)
            {
                // Fallback in-place overwrite without truncating to 0 bytes before writing
                using var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                fs.Seek(0, SeekOrigin.Begin);
                fs.Write(bytes, 0, bytes.Length);
                fs.SetLength(bytes.Length);
                fs.Flush(flushToDisk: true);
                savedPrimary = true;
            }

            if (savedPrimary)
            {
                try
                {
                    WriteBytesDurable(bakTmp, bytes);
                    File.Move(bakTmp, bakPath, overwrite: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Best-effort backup update
                }
            }
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best-effort */ }
            try { if (File.Exists(bakTmp)) File.Delete(bakTmp); } catch { /* best-effort */ }
        }
    }

    public static WatchdogState? LoadState(string path)
    {
        WatchdogState? primary = TryLoadStateFile(path);
        if (primary != null)
            return primary;

        string bakPath = path + ".bak";
        if (File.Exists(bakPath))
            return TryLoadStateFile(bakPath);

        return null;
    }

    private static WatchdogState? TryLoadStateFile(string path)
    {
        if (!File.Exists(path))
            return null;

        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                string json = sr.ReadToEnd();
                return JsonSerializer.Deserialize<WatchdogState>(json, JsonOptions);
            }
            catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException or JsonException) && attempt < 4)
            {
                Thread.Sleep(20);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }

        return null;
    }

    public static bool IsProcessAliveMatchingStartTime(int pid, DateTime? expectedStartUtc)
    {
        if (pid <= 0) return false;
        try
        {
            using Process p = Process.GetProcessById(pid);
            if (p.HasExited) return false;
            if (!expectedStartUtc.HasValue) return true;

            try
            {
                DateTime actualUtc = p.StartTime.ToUniversalTime();
                return Math.Abs((actualUtc - expectedStartUtc.Value).TotalSeconds) < 5.0;
            }
            catch (Win32Exception)
            {
                return !p.HasExited;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            return true;
        }
    }

    public static IReadOnlyList<(string StatePath, WatchdogState State)> FindStaleUnrecoveredStates(string logsDir, int currentPid)
    {
        if (string.IsNullOrWhiteSpace(logsDir) || !Directory.Exists(logsDir))
            return [];

        var stale = new List<(string StatePath, WatchdogState State)>();
        foreach (string file in Directory.EnumerateFiles(logsDir, "watchdog-state-*.json"))
        {
            WatchdogState? st = LoadState(file);
            if (st == null || st.CleanExit || st.RecoveryCompleted || st.ParentPid == currentPid)
                continue;

            if (!IsProcessAliveMatchingStartTime(st.ParentPid, st.ParentStartTimeUtc))
                stale.Add((file, st));
        }

        return stale;
    }

    public static void WriteBytesDurable(string path, byte[] bytes)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        fs.Write(bytes, 0, bytes.Length);
        fs.Flush(flushToDisk: true);
    }

    public static string ResolveHeartbeatFileName(string stateFileName)
    {
        if (string.IsNullOrWhiteSpace(stateFileName))
            return string.Empty;

        string hbName = stateFileName.StartsWith("watchdog-state-app-", StringComparison.OrdinalIgnoreCase)
            ? "watchdog-hb-app-" + stateFileName["watchdog-state-app-".Length..]
            : stateFileName.StartsWith("watchdog-state-", StringComparison.OrdinalIgnoreCase)
                ? "watchdog-hb-" + stateFileName["watchdog-state-".Length..]
                : stateFileName;

        if (hbName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            hbName = hbName[..^".json".Length] + ".txt";

        return hbName;
    }

    public static void CleanupWatchdogFiles(string? statePath, string? heartbeatPath)
    {
        try { if (!string.IsNullOrWhiteSpace(statePath) && File.Exists(statePath)) File.Delete(statePath); } catch { /* best-effort */ }
        try { if (!string.IsNullOrWhiteSpace(statePath) && File.Exists(statePath + ".bak")) File.Delete(statePath + ".bak"); } catch { /* best-effort */ }
        try { if (!string.IsNullOrWhiteSpace(heartbeatPath) && File.Exists(heartbeatPath)) File.Delete(heartbeatPath); } catch { /* best-effort */ }
    }

    public static bool IsLoopFreshForHeartbeat(long lastLoopCompletedUtcTicks, DateTime nowUtc, double maxStallSec = 15.0)
    {
        if (lastLoopCompletedUtcTicks <= 0)
            return false;
        double ageSec = (nowUtc - new DateTime(lastLoopCompletedUtcTicks, DateTimeKind.Utc)).TotalSeconds;
        return ageSec <= maxStallSec;
    }

    public static void TouchHeartbeat(string path, DateTime utcNow)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        string payload = utcNow.Ticks.ToString(CultureInfo.InvariantCulture);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                fs.SetLength(0);
                using var sw = new StreamWriter(fs, new UTF8Encoding(false));
                sw.Write(payload);
                sw.Flush();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 2)
            {
                Thread.Sleep(25);
            }
        }
    }

    public static bool IsHeartbeatStale(string path, DateTime utcNow, int timeoutMs)
    {
        if (!File.Exists(path))
            return true;

        try
        {
            string raw;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs, Encoding.UTF8))
            {
                raw = sr.ReadToEnd().Trim();
            }

            if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks))
            {
                var lastBeat = new DateTime(ticks, DateTimeKind.Utc);
                return (utcNow - lastBeat).TotalMilliseconds > timeoutMs;
            }

            DateTime mtime = File.GetLastWriteTimeUtc(path);
            return (utcNow - mtime).TotalMilliseconds > timeoutMs;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // transient read contention while parent writes
        }
    }
}
