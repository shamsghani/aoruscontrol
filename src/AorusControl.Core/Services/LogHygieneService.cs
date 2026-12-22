using System.Runtime.InteropServices;

namespace AorusControl.Core.Services;

public enum LogDeleteMode
{
    RecycleBin,
    Permanent
}

public sealed record LogFolderStats(
    int TotalFileCount,
    long TotalBytes,
    int TelemetryCsvCount,
    int GovLogCount,
    int SummaryCount,
    int WatchdogArtifactCount,
    DateTime? OldestFileLocal,
    DateTime? NewestFileLocal)
{
    public double TotalMegabytes => TotalBytes / (1024.0 * 1024.0);
}

public sealed record LogCleanupCandidate(
    string FullPath,
    string FileName,
    long Bytes,
    DateTime LastWriteLocal)
{
    public string DisplayLine =>
        $"{FileName} ({(Bytes >= 1024 * 1024 ? $"{Bytes / (1024.0 * 1024.0):F2} MB" : $"{Math.Max(0.1, Bytes / 1024.0):F1} KB")} · {LastWriteLocal:yyyy-MM-dd HH:mm})";
}

public sealed record LogCleanupPlan(
    string ModeDescription,
    IReadOnlyList<LogCleanupCandidate> Candidates,
    long TotalBytesToFree,
    LogDeleteMode DeleteMode = LogDeleteMode.RecycleBin)
{
    public double TotalMegabytesToFree => TotalBytesToFree / (1024.0 * 1024.0);
}

public sealed record LogCleanupResult(
    int DeletedCount,
    long BytesFreed,
    int FailedCount,
    LogDeleteMode DeleteMode = LogDeleteMode.RecycleBin);

/// <summary>
/// Opt-in log folder scanner and cleanup planner.
/// Never deletes files automatically — callers must preview a LogCleanupPlan and
/// obtain explicit user confirmation before calling ExecuteCleanup.
/// Protected files (active logs, crash-ack markers, session markers, GPU lock marker,
/// and all watchdog state/heartbeat artifacts) are NEVER eligible for deletion.
/// </summary>
public static class LogHygieneService
{
    private static readonly HashSet<string> ProtectedFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "last-ack-kp41.txt",
        "last-session.json",
        "gpu-clock-lock.marker"
    };

    public static LogFolderStats ScanFolder(string logsDir)
    {
        if (string.IsNullOrWhiteSpace(logsDir) || !Directory.Exists(logsDir))
            return new LogFolderStats(0, 0, 0, 0, 0, 0, null, null);

        int totalCount = 0;
        long totalBytes = 0;
        int csvCount = 0;
        int govCount = 0;
        int sumCount = 0;
        int wdCount = 0;
        DateTime? oldest = null;
        DateTime? newest = null;

        try
        {
            foreach (FileInfo fi in new DirectoryInfo(logsDir).EnumerateFiles("*", SearchOption.TopDirectoryOnly))
            {
                totalCount++;
                totalBytes += fi.Length;
                string name = fi.Name;
                if (name.StartsWith("telemetry-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    csvCount++;
                else if (name.StartsWith("governor-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
                    govCount++;
                else if (name.StartsWith("summary-", StringComparison.OrdinalIgnoreCase) &&
                         (name.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
                    sumCount++;
                else if (name.StartsWith("watchdog-", StringComparison.OrdinalIgnoreCase))
                    wdCount++;

                DateTime lwt = fi.LastWriteTime;
                oldest = oldest.HasValue ? (lwt < oldest.Value ? lwt : oldest.Value) : lwt;
                newest = newest.HasValue ? (lwt > newest.Value ? lwt : newest.Value) : lwt;
            }
        }
        catch
        {
            // Return best-effort partial stats
        }

        return new LogFolderStats(totalCount, totalBytes, csvCount, govCount, sumCount, wdCount, oldest, newest);
    }

    public static LogCleanupPlan PlanCleanupByAge(
        string logsDir,
        int keepDays,
        IReadOnlySet<string>? activePaths = null)
    {
        int safeDays = Math.Clamp(keepDays, 1, 3650);
        DateTime cutoffLocal = DateTime.Now.AddDays(-safeDays);
        List<LogCleanupCandidate> eligible = EnumerateEligibleFiles(logsDir, activePaths);
        var candidates = eligible
            .Where(f => f.LastWriteLocal < cutoffLocal)
            .OrderBy(f => f.LastWriteLocal)
            .ToList();
        return new LogCleanupPlan(
            $"Older than {safeDays} day(s) (before {cutoffLocal:yyyy-MM-dd HH:mm})",
            candidates,
            candidates.Sum(c => c.Bytes));
    }

    public static LogCleanupPlan PlanCleanupByMaxSizeMb(
        string logsDir,
        double maxTotalMb,
        IReadOnlySet<string>? activePaths = null)
    {
        double safeMaxMb = Math.Clamp(maxTotalMb, 1.0, 50_000.0);
        long targetBytes = (long)(safeMaxMb * 1024.0 * 1024.0);
        LogFolderStats stats = ScanFolder(logsDir);
        if (stats.TotalBytes <= targetBytes)
            return new LogCleanupPlan($"Cap <= {safeMaxMb:F0} MB (already under limit)", [], 0);

        long needToFree = stats.TotalBytes - targetBytes;
        List<LogCleanupCandidate> eligible = EnumerateEligibleFiles(logsDir, activePaths)
            .OrderBy(f => f.LastWriteLocal)
            .ToList();

        var chosen = new List<LogCleanupCandidate>();
        long freed = 0;
        foreach (LogCleanupCandidate cand in eligible)
        {
            if (freed >= needToFree) break;
            chosen.Add(cand);
            freed += cand.Bytes;
        }

        return new LogCleanupPlan($"Cap <= {safeMaxMb:F0} MB (oldest archived logs first)", chosen, freed);
    }

    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref ShFileOpStruct fileOp);

    private static bool TrySendToRecycleBin(string fullPath, out int errorCode)
    {
        string normalized = Path.GetFullPath(fullPath);
        var op = new ShFileOpStruct
        {
            hwnd = IntPtr.Zero,
            wFunc = FoDelete,
            pFrom = normalized + "\0\0",
            pTo = null,
            fFlags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi,
            fAnyOperationsAborted = false,
            hNameMappings = IntPtr.Zero,
            lpszProgressTitle = null
        };
        errorCode = SHFileOperationW(ref op);
        return errorCode == 0 && !op.fAnyOperationsAborted && !File.Exists(normalized);
    }

    public static LogCleanupResult ExecuteCleanup(LogCleanupPlan plan, bool useRecycleBin = true)
    {
        ArgumentNullException.ThrowIfNull(plan);
        LogDeleteMode effectiveMode = useRecycleBin ? LogDeleteMode.RecycleBin : LogDeleteMode.Permanent;
        int deleted = 0;
        int failed = 0;
        long bytesFreed = 0;

        foreach (LogCleanupCandidate cand in plan.Candidates)
        {
            if (!IsEligibleFileName(cand.FileName))
            {
                failed++;
                continue;
            }

            try
            {
                if (!File.Exists(cand.FullPath))
                    continue;

                if (useRecycleBin)
                {
                    if (TrySendToRecycleBin(cand.FullPath, out _))
                    {
                        deleted++;
                        bytesFreed += cand.Bytes;
                    }
                    else
                    {
                        // Never silently fall back to permanent deletion when Recycle Bin was promised.
                        failed++;
                    }
                }
                else
                {
                    File.Delete(cand.FullPath);
                    deleted++;
                    bytesFreed += cand.Bytes;
                }
            }
            catch
            {
                failed++;
            }
        }

        return new LogCleanupResult(deleted, bytesFreed, failed, effectiveMode);
    }

    private static List<LogCleanupCandidate> EnumerateEligibleFiles(string logsDir, IReadOnlySet<string>? activePaths)
    {
        var result = new List<LogCleanupCandidate>();
        if (string.IsNullOrWhiteSpace(logsDir) || !Directory.Exists(logsDir))
            return result;

        HashSet<string> normalizedActive = new(StringComparer.OrdinalIgnoreCase);
        if (activePaths != null)
        {
            foreach (string p in activePaths)
            {
                if (!string.IsNullOrWhiteSpace(p))
                {
                    try { normalizedActive.Add(Path.GetFullPath(p)); }
                    catch { normalizedActive.Add(p); }
                }
            }
        }

        try
        {
            foreach (FileInfo fi in new DirectoryInfo(logsDir).EnumerateFiles("*", SearchOption.TopDirectoryOnly))
            {
                if (!IsEligibleFileName(fi.Name)) continue;
                if (normalizedActive.Contains(fi.FullName)) continue;
                result.Add(new LogCleanupCandidate(fi.FullName, fi.Name, fi.Length, fi.LastWriteTime));
            }
        }
        catch
        {
            // best-effort
        }

        return result;
    }

    public static bool IsEligibleFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        if (ProtectedFileNames.Contains(fileName)) return false;
        if (fileName.StartsWith("watchdog-", StringComparison.OrdinalIgnoreCase)) return false;

        return (fileName.StartsWith("telemetry-", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) ||
               (fileName.StartsWith("governor-", StringComparison.OrdinalIgnoreCase) && fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) ||
               (fileName.StartsWith("summary-", StringComparison.OrdinalIgnoreCase) &&
                (fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))) ||
               fileName.Equals("test-harness-rejected.log", StringComparison.OrdinalIgnoreCase);
    }
}
