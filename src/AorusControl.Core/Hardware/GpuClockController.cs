using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AorusControl.Core.Hardware;

public sealed record SupportedClocksInfo(
    bool Success,
    int MinGraphicsMHz,
    int MaxGraphicsMHz,
    int GraphicsClockCount,
    IReadOnlyList<int> MemoryTiersMHz,
    string? Error);

public sealed record GpuClockStatus(
    bool Success,
    int? CurrentSmMHz,
    int? CurrentGraphicsMHz,
    int? CurrentMemoryMHz,
    int? MaxSmMHz,
    string? PState,
    int? TempC,
    double? PowerWatts,
    double? PowerLimitW,
    double? EnforcedPowerLimitW,
    bool AppClocksSettingActive,
    string? Error);

public sealed record GpuClockActionResult(
    bool Success,
    bool Verified,
    string Action,
    int? MinMHz,
    int? MaxMHz,
    GpuClockStatus? ReadBack,
    string Message);

public sealed record GpuLockMarker(
    int Pid,
    DateTime CreatedUtc,
    int MinMHz,
    int MaxMHz,
    int? OriginalPowerLimitWatts = null,
    DateTime? ProcessStartTimeUtc = null);

/// <summary>
/// Manages NVIDIA GPU clock lock/reset via nvidia-smi and tracks crash-safe marker files.
/// </summary>
public static class GpuClockController
{
    public const int MinSupportedClockMHz = 210;
    public const int MaxSupportedClockMHz = 3105;
    public const int DefaultTestLockMaxMHz = 600;
    public const int DefaultGovernorClampMaxMHz = 1500;
    public const int MinGovernorClampMaxMHz = 900;
    public const int MaxGovernorClampMaxMHz = 2400;

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly Regex MemTierRegex = new(@"^\s*Memory\s*:\s*(\d+)\s*MHz", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex GfxClockRegex = new(@"^\s*Graphics\s*:\s*(\d+)\s*MHz", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AppClocksActiveRegex = new(@"Applications\s+Clocks\s+Setting\s*:\s*Active", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string GetDefaultMarkerPath(string? baseDir = null)
    {
        string root = string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir;
        return Path.Combine(root, "logs", "gpu-clock-lock.marker");
    }

    public static int SanitizeGovernorClampMaxMHz(int maxMHz) =>
        Math.Clamp(maxMHz, MinGovernorClampMaxMHz, MaxGovernorClampMaxMHz);

    public static void ValidateLockRange(int minMHz, int maxMHz)
    {
        if (minMHz < MinSupportedClockMHz || minMHz > MaxSupportedClockMHz)
        {
            throw new ArgumentOutOfRangeException(
                nameof(minMHz),
                minMHz,
                $"GPU min clock must be within {MinSupportedClockMHz}..{MaxSupportedClockMHz} MHz.");
        }

        if (maxMHz < minMHz || maxMHz > MaxSupportedClockMHz)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxMHz),
                maxMHz,
                $"GPU max clock must be within {minMHz}..{MaxSupportedClockMHz} MHz.");
        }
    }

    public static SupportedClocksInfo ParseSupportedClocks(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return new SupportedClocksInfo(false, 0, 0, 0, [], "Empty SUPPORTED_CLOCKS output");

        var memSet = new HashSet<int>();
        var gfxSet = new HashSet<int>();

        foreach (string raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            Match mMem = MemTierRegex.Match(raw);
            if (mMem.Success && int.TryParse(mMem.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mem))
                memSet.Add(mem);

            Match mGfx = GfxClockRegex.Match(raw);
            if (mGfx.Success && int.TryParse(mGfx.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int gfx))
                gfxSet.Add(gfx);
        }

        if (gfxSet.Count == 0)
            return new SupportedClocksInfo(false, 0, 0, 0, [], "No supported graphics clocks found");

        var memList = memSet.OrderBy(x => x).ToList();
        var gfxList = gfxSet.OrderBy(x => x).ToList();
        return new SupportedClocksInfo(true, gfxList[0], gfxList[^1], gfxList.Count, memList, null);
    }

    public static bool ParseAppClocksActive(string performanceOutput) =>
        !string.IsNullOrWhiteSpace(performanceOutput) && AppClocksActiveRegex.IsMatch(performanceOutput);

    public static GpuClockStatus ParseQueryCsv(string csvLine, bool appClocksActive)
    {
        if (string.IsNullOrWhiteSpace(csvLine))
            return new GpuClockStatus(false, null, null, null, null, null, null, null, null, null, appClocksActive, "Empty nvidia-smi query output");

        string firstLine = csvLine.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0].Trim();
        string[] parts = firstLine.Split(',');
        if (parts.Length < 9)
            return new GpuClockStatus(false, null, null, null, null, null, null, null, null, null, appClocksActive, $"Unexpected CSV column count ({parts.Length}): {firstLine}");

        return new GpuClockStatus(
            Success: true,
            CurrentSmMHz: ParseNullableInt(parts[0]),
            CurrentGraphicsMHz: ParseNullableInt(parts[1]),
            CurrentMemoryMHz: ParseNullableInt(parts[2]),
            MaxSmMHz: ParseNullableInt(parts[3]),
            PState: parts[4].Trim(),
            TempC: ParseNullableInt(parts[5]),
            PowerWatts: ParseNullableDouble(parts[6]),
            PowerLimitW: ParseNullableDouble(parts[7]),
            EnforcedPowerLimitW: ParseNullableDouble(parts[8]),
            AppClocksSettingActive: appClocksActive,
            Error: null);
    }

    public static void SaveMarker(string path, GpuLockMarker marker)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = JsonSerializer.Serialize(marker, JsonOpts);
        string tmp = $"{path}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";

        try
        {
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    File.WriteAllText(tmp, json, new UTF8Encoding(false));
                    File.Move(tmp, path, overwrite: true);
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 5)
                {
                    Thread.Sleep(25);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    break;
                }
            }

            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            using var sw = new StreamWriter(fs, new UTF8Encoding(false));
            sw.Write(json);
            sw.Flush();
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { /* best-effort */ }
        }
    }

    public static GpuLockMarker? LoadMarker(string path)
    {
        if (!File.Exists(path)) return null;
        for (int attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                return JsonSerializer.Deserialize<GpuLockMarker>(sr.ReadToEnd(), JsonOpts);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 3)
            {
                Thread.Sleep(20);
            }
            catch
            {
                return null;
            }
        }
        return null;
    }

    public static void DeleteMarker(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // best-effort marker removal
        }
    }

    public static SupportedClocksInfo QuerySupportedClocks()
    {
        if (!RunNvidiaSmi("-q -d SUPPORTED_CLOCKS", out string stdout, out string stderr, out int code) || code != 0)
        {
            string err = string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim();
            return new SupportedClocksInfo(false, 0, 0, 0, [], $"nvidia-smi exit {code}: {err}");
        }

        return ParseSupportedClocks(stdout);
    }

    public static IReadOnlyList<string> QueryGpuProcesses()
    {
        if (!RunNvidiaSmi("pmon -c 1", out string stdout, out _, out int code) || code != 0)
            return [];

        var procs = new List<string>();
        foreach (string raw in stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            string[] cols = Regex.Split(line, @"\s+");
            if (cols.Length >= 9 && int.TryParse(cols[1], out int pid))
            {
                string name = string.Join(" ", cols.Skip(8));
                procs.Add($"PID={pid} ({cols[2]}): {name}");
            }
        }
        return procs;
    }

    public static GpuClockStatus ReadClockStatus(bool includePerfQuery = true)
    {
        if (!RunNvidiaSmi(
                "--query-gpu=clocks.sm,clocks.gr,clocks.mem,clocks.max.sm,pstate,temperature.gpu,power.draw,power.limit,enforced.power.limit --format=csv,noheader,nounits",
                out string csvOut,
                out string csvErr,
                out int csvCode) || csvCode != 0)
        {
            string err = string.IsNullOrWhiteSpace(csvErr) ? csvOut.Trim() : csvErr.Trim();
            return new GpuClockStatus(false, null, null, null, null, null, null, null, null, null, false, $"nvidia-smi query exit {csvCode}: {err}");
        }

        bool appActive = false;
        if (includePerfQuery && RunNvidiaSmi("-q -d PERFORMANCE", out string perfOut, out _, out int perfCode) && perfCode == 0)
            appActive = ParseAppClocksActive(perfOut);

        return ParseQueryCsv(csvOut, appActive);
    }

    public static GpuClockActionResult LockGpuClocks(int minMHz, int maxMHz, string? markerPath = null)
    {
        string resolvedMarker = string.IsNullOrWhiteSpace(markerPath) ? GetDefaultMarkerPath() : markerPath;
        return LockGpuClocksCore(
            minMHz,
            maxMHz,
            resolvedMarker,
            args =>
            {
                bool ok = RunNvidiaSmi(args, out string stdout, out string stderr, out int code);
                return (ok, stdout, stderr, code);
            },
            () => ReadClockStatus(includePerfQuery: false),
            verifyDelayMs: 150);
    }

    public static GpuClockActionResult LockGpuClocksCore(
        int minMHz,
        int maxMHz,
        string markerPath,
        Func<string, (bool Ok, string Stdout, string Stderr, int ExitCode)> runNvidiaSmi,
        Func<GpuClockStatus> readClockStatus,
        int verifyDelayMs = 150)
    {
        ValidateLockRange(minMHz, maxMHz);
        ArgumentNullException.ThrowIfNull(runNvidiaSmi);
        ArgumentNullException.ThrowIfNull(readClockStatus);

        // Preserve any prior lock marker so a failed re-lock never blinds crash/watchdog recovery.
        GpuLockMarker? priorMarker = LoadMarker(markerPath);
        SaveMarker(markerPath, new GpuLockMarker(Environment.ProcessId, DateTime.UtcNow, minMHz, maxMHz, ProcessStartTimeUtc: TryGetCurrentProcessStartTimeUtc()));

        var (ok, stdout, stderr, code) = runNvidiaSmi($"--lock-gpu-clocks={minMHz},{maxMHz}");
        if (!ok || code != 0)
        {
            if (priorMarker != null)
                SaveMarker(markerPath, priorMarker);
            else
                DeleteMarker(markerPath);

            string err = CombineOutput(stdout, stderr);
            return new GpuClockActionResult(false, false, "lock", minMHz, maxMHz, null, $"--lock-gpu-clocks={minMHz},{maxMHz} failed (exit {code}): {err}");
        }

        GpuClockStatus rb = readClockStatus();
        bool verified = rb.Success && rb.CurrentSmMHz.HasValue && rb.CurrentSmMHz.Value <= maxMHz + 45;
        for (int attempt = 1; !verified && attempt < 4; attempt++)
        {
            if (verifyDelayMs > 0)
                Thread.Sleep(verifyDelayMs);
            rb = readClockStatus();
            verified = rb.Success && rb.CurrentSmMHz.HasValue && rb.CurrentSmMHz.Value <= maxMHz + 45;
        }

        return new GpuClockActionResult(
            true,
            verified,
            "lock",
            minMHz,
            maxMHz,
            rb,
            $"Locked GPU clocks {minMHz}..{maxMHz} MHz | SM={rb.CurrentSmMHz?.ToString() ?? "--"} MHz P={rb.PState ?? "--"} | {CollapseLines(stdout)}");
    }

    public static GpuClockActionResult ResetGpuClocks(string? markerPath = null)
    {
        string resolvedMarker = string.IsNullOrWhiteSpace(markerPath) ? GetDefaultMarkerPath() : markerPath;
        if (!RunNvidiaSmi("--reset-gpu-clocks", out string stdout, out string stderr, out int code) || code != 0)
        {
            string err = CombineOutput(stdout, stderr);
            return new GpuClockActionResult(false, false, "reset", null, null, null, $"--reset-gpu-clocks failed (exit {code}): {err}");
        }

        DeleteMarker(resolvedMarker);
        GpuClockStatus rb = ReadClockStatus(includePerfQuery: false);
        bool verified = rb.Success;
        return new GpuClockActionResult(
            true,
            verified,
            "reset",
            null,
            null,
            rb,
            $"Reset GPU clocks | SM={rb.CurrentSmMHz?.ToString() ?? "--"} MHz P={rb.PState ?? "--"} | {CollapseLines(stdout)}");
    }

    public static bool TryRecoverStaleLockOnStartup(string? markerPath, out string message)
    {
        string resolvedMarker = string.IsNullOrWhiteSpace(markerPath) ? GetDefaultMarkerPath() : markerPath;
        GpuLockMarker? marker = LoadMarker(resolvedMarker);
        bool staleMarker = marker != null && marker.Pid != Environment.ProcessId && !Services.WatchdogProtocol.IsProcessAliveMatchingStartTime(marker.Pid, marker.ProcessStartTimeUtc);

        bool activeAppLock = false;
        if (!staleMarker)
        {
            GpuClockStatus status = ReadClockStatus(includePerfQuery: true);
            activeAppLock = status.Success && status.AppClocksSettingActive;
        }

        if (!staleMarker && !activeAppLock)
        {
            message = "No stale GPU clock lock detected.";
            return false;
        }

        string cause = staleMarker
            ? $"stale marker from dead PID={marker!.Pid} ({marker.MinMHz}..{marker.MaxMHz} MHz)"
            : "Applications Clocks Setting=Active at startup";
        GpuClockActionResult reset = ResetGpuClocks(resolvedMarker);
        string plNote = "";
        if (marker?.OriginalPowerLimitWatts is int origW)
        {
            GpuClockActionResult plRes = RestoreGpuPowerLimit(origW, resolvedMarker);
            plNote = $" | {plRes.Message}";
        }
        message = reset.Success
            ? $"Recovered from {cause}: {reset.Message}{plNote}"
            : $"Detected {cause}, but reset failed: {reset.Message}{plNote}";
        return true;
    }

    public static GpuClockActionResult RestoreGpuPowerLimit(int originalWatts, string? markerPath = null)
    {
        string resolvedMarker = string.IsNullOrWhiteSpace(markerPath) ? GetDefaultMarkerPath() : markerPath;
        if (!RunNvidiaSmi($"-pl {originalWatts}", out string stdout, out string stderr, out int code) || code != 0)
        {
            string err = CombineOutput(stdout, stderr);
            return new GpuClockActionResult(false, false, "restore-power-limit", originalWatts, originalWatts, ReadClockStatus(), $"nvidia-smi -pl {originalWatts} failed (exit {code}): {err}");
        }

        DeleteMarker(resolvedMarker);
        GpuClockStatus rb = ReadClockStatus();
        int? curLimit = rb.PowerLimitW.HasValue
            ? (int)Math.Round(rb.PowerLimitW.Value)
            : (rb.EnforcedPowerLimitW.HasValue ? (int)Math.Round(rb.EnforcedPowerLimitW.Value) : null);
        bool verified = curLimit == originalWatts;
        return new GpuClockActionResult(
            true,
            verified,
            "restore-power-limit",
            originalWatts,
            originalWatts,
            rb,
            $"Restored power limit to {originalWatts}W | ReadBack: PowerLimit={rb.PowerLimitW?.ToString("F1") ?? "[N/A]"}W Enforced={rb.EnforcedPowerLimitW?.ToString("F1") ?? "--"}W | {CombineOutput(stdout, stderr)}");
    }

    public static (bool Supported, int ExitCode, string Output, int? RecordedOriginalWatts, GpuClockStatus Before, GpuClockStatus After, string? RestoreMessage) TestPowerLimitWrite(
        int requestedWatts,
        string? markerPath = null)
    {
        GpuClockStatus before = ReadClockStatus();
        int? recordedOriginal = before.PowerLimitW.HasValue
            ? (int)Math.Round(before.PowerLimitW.Value)
            : (before.EnforcedPowerLimitW.HasValue ? (int)Math.Round(before.EnforcedPowerLimitW.Value) : null);

        if (!recordedOriginal.HasValue)
        {
            return (false, -1, "Refused -pl write: could not read original GPU power limit baseline.", null, before, before, null);
        }

        string resolvedMarker = string.IsNullOrWhiteSpace(markerPath) ? GetDefaultMarkerPath() : markerPath;
        SaveMarker(resolvedMarker, new GpuLockMarker(Environment.ProcessId, DateTime.UtcNow, 0, 0, recordedOriginal.Value));

        if (!RunNvidiaSmi($"-pl {requestedWatts}", out string stdout, out string stderr, out int code))
        {
            DeleteMarker(resolvedMarker);
            return (false, code, CombineOutput(stdout, stderr), recordedOriginal, before, ReadClockStatus(), null);
        }

        string output = CombineOutput(stdout, stderr);
        if (code == 0)
        {
            GpuClockActionResult restore = RestoreGpuPowerLimit(recordedOriginal.Value, resolvedMarker);
            return (true, code, output, recordedOriginal, before, ReadClockStatus(), restore.Message);
        }

        DeleteMarker(resolvedMarker);
        return (false, code, output, recordedOriginal, before, ReadClockStatus(), null);
    }

    private static DateTime? TryGetCurrentProcessStartTimeUtc()
    {
        try
        {
            using Process cur = Process.GetCurrentProcess();
            return cur.StartTime.ToUniversalTime();
        }
        catch
        {
            return null;
        }
    }

    private static string CollapseLines(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        return string.Join(' ', s.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static bool RunNvidiaSmi(string arguments, out string stdout, out string stderr, out int exitCode)
    {
        stdout = "";
        stderr = "";
        exitCode = -1;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("nvidia-smi", arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (proc == null)
            {
                stderr = "Failed to start nvidia-smi";
                return false;
            }

            Task<string> outTask = proc.StandardOutput.ReadToEndAsync();
            Task<string> errTask = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit(10000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
                try { Task.WhenAll(outTask, errTask).Wait(500); } catch { /* ignore */ }
                stderr = "nvidia-smi timed out";
                return false;
            }

            try { Task.WhenAll(outTask, errTask).Wait(2000); } catch { /* ignore */ }
            stdout = outTask.IsCompletedSuccessfully ? outTask.Result : string.Empty;
            stderr = errTask.IsCompletedSuccessfully ? errTask.Result : string.Empty;
            exitCode = proc.ExitCode;
            return true;
        }
        catch (Exception ex)
        {
            stderr = ex.Message;
            return false;
        }
    }

    private static string CombineOutput(string stdout, string stderr)
    {
        string s1 = stdout.Trim();
        string s2 = stderr.Trim();
        if (string.IsNullOrEmpty(s1)) return s2;
        if (string.IsNullOrEmpty(s2)) return s1;
        return $"{s1} | {s2}";
    }

    private static int? ParseNullableInt(string raw) =>
        int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : null;

    private static double? ParseNullableDouble(string raw) =>
        double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;
}
