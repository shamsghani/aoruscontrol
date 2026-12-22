using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;

namespace AorusControl.Core.Services;

public sealed record UncleanShutdownReport(
    bool Detected,
    long? Kp41RecordId,
    DateTime? Kp41TimeLocal,
    int BugcheckCode,
    string? SessionCsvPath,
    IReadOnlyList<string> LastRowSummaries,
    string Headline);

public sealed record ForensicsSnapshot(
    bool UncleanShutdownDetected,
    long? Kp41RecordId,
    DateTime? Kp41TimeLocal,
    int BugcheckCode,
    bool EventLogReadable,
    string EventLogStatusNote,
    int StaleWatchdogCount,
    IReadOnlyList<string> StaleWatchdogFiles,
    string? SessionCsvPath,
    IReadOnlyList<string> LastRowSummaries,
    IReadOnlyList<string> NonAdminLimitations,
    string Headline);

/// <summary>
/// Detects real unclean shutdowns (Windows Kernel-Power Event 41 excluding Fast Startup
/// 0xC00000D4 SleepInProgress=6 false alarms) and surfaces the last flushed CSV rows.
/// </summary>
public static class CrashRecoveryInspector
{
    private const long FastStartupBootError = 0xC00000D4;

    public static bool IsRealUncleanShutdown(int sleepInProgress, long bootAppStatus) =>
        sleepInProgress != 6 && bootAppStatus != FastStartupBootError;

    public static UncleanShutdownReport CheckForUncleanShutdown(string logsDir, int tailRows = 5)
    {
        Directory.CreateDirectory(logsDir);
        string ackPath = Path.Combine(logsDir, "last-ack-kp41.txt");
        string sessionPath = Path.Combine(logsDir, "last-session.json");

        long? ackedRecordId = TryReadAckRecordId(ackPath);
        LoggingSessionMarker? marker = TryReadSessionMarker(sessionPath);

        var latestRealKp41 = QueryLatestRealKp41();
        if (!ackedRecordId.HasValue && latestRealKp41.HasValue)
        {
            // First Stage 4 launch: only alert immediately if a crash happened within 12h or during an unclosed logging session;
            // otherwise seed ack with old historical record IDs (e.g. 2026-12-10) so they don't falsely alert as new crashes.
            bool unclosedSession = marker is { CleanStop: false };
            bool recentCrash = (DateTime.Now - latestRealKp41.Value.TimeLocal).TotalHours <= 12.0;
            if (!unclosedSession && !recentCrash)
            {
                WriteAckRecordId(ackPath, latestRealKp41.Value.RecordId);
                return new UncleanShutdownReport(false, null, null, 0, null, [], "No new unclean shutdown detected.");
            }
        }

        bool newKp41 = latestRealKp41.HasValue && (!ackedRecordId.HasValue || latestRealKp41.Value.RecordId > ackedRecordId.Value);
        bool unclosedLog = marker is { CleanStop: false } && File.Exists(marker.CsvPath);

        if (!newKp41 && !unclosedLog)
            return new UncleanShutdownReport(false, null, null, 0, null, [], "No new unclean shutdown detected.");

        string? csvPath = ResolveSessionCsv(logsDir, marker, latestRealKp41?.TimeLocal);
        IReadOnlyList<string> lastRows = !string.IsNullOrEmpty(csvPath) && File.Exists(csvPath)
            ? ParseLastCsvRows(csvPath, tailRows)
            : [];

        string headline = newKp41
            ? $"Unclean shutdown detected (Kernel-Power 41 at {latestRealKp41!.Value.TimeLocal:yyyy-MM-dd HH:mm:ss}, BugCheck={latestRealKp41.Value.BugcheckCode}, RecordId={latestRealKp41.Value.RecordId})."
            : $"Previous logging session ended unexpectedly without Stop ({Path.GetFileName(csvPath)}).";

        return new UncleanShutdownReport(
            true,
            latestRealKp41?.RecordId,
            latestRealKp41?.TimeLocal,
            latestRealKp41?.BugcheckCode ?? 0,
            csvPath,
            lastRows,
            headline);
    }

    public static void Acknowledge(string logsDir, long? recordId)
    {
        Directory.CreateDirectory(logsDir);
        if (recordId.HasValue)
            WriteAckRecordId(Path.Combine(logsDir, "last-ack-kp41.txt"), recordId.Value);

        string sessionPath = Path.Combine(logsDir, "last-session.json");
        LoggingSessionMarker? marker = TryReadSessionMarker(sessionPath);
        if (marker is { CleanStop: false })
        {
            try
            {
                string json = JsonSerializer.Serialize(marker with { CleanStop = true }, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(sessionPath, json, new UTF8Encoding(false));
            }
            catch { /* ignore */ }
        }
    }

    public static IReadOnlyList<string> ParseLastCsvRows(string csvPath, int maxRows)
    {
        if (!File.Exists(csvPath) || maxRows <= 0)
            return [];

        string[] allLines;
        try
        {
            using var fs = new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs, Encoding.UTF8);
            allLines = sr.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        }
        catch
        {
            return [];
        }

        if (allLines.Length < 2)
            return [];

        List<string> header = SessionAnalyzer.SplitCsvLine(allLines[0]);
        var idx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < header.Count; i++)
            idx[header[i]] = i;

        string Get(List<string> row, string col) =>
            idx.TryGetValue(col, out int c) && c < row.Count ? row[c] : "";

        var result = new List<string>(maxRows);
        int start = Math.Max(1, allLines.Length - maxRows);
        for (int r = start; r < allLines.Length; r++)
        {
            List<string> cols = SessionAnalyzer.SplitCsvLine(allLines[r]);
            if (cols.Count == 0) continue;

            string ts = Get(cols, "timestamp_local");
            string cpu = Get(cols, "cpu_temp_c");
            string pkg = Get(cols, "hwinfo_cpu_pkg_c");
            string pkgW = Get(cols, "hwinfo_cpu_pkg_w");
            string gpu = Get(cols, "gpu_temp_nvml_c");
            if (string.IsNullOrEmpty(gpu)) gpu = Get(cols, "gpu_temp_ec_c");
            string hot = Get(cols, "hwinfo_gpu_hotspot_c");
            string gPwr = Get(cols, "gpu_power_w");
            string f1 = Get(cols, "fan1_rpm");
            string f2 = Get(cols, "fan2_rpm");
            string batR = Get(cols, "battery_rate_w");
            string ac = Get(cols, "on_ac");
            string throt = Get(cols, "hwinfo_throttle_flags");

            var parts = new List<string> { ts };
            parts.Add($"CPU={cpu}C" + (!string.IsNullOrEmpty(pkg) ? $" (Pkg {pkg}C/{pkgW}W)" : ""));
            parts.Add($"GPU={gpu}C" + (!string.IsNullOrEmpty(hot) ? $" (Hot {hot}C)" : "") + $" {gPwr}W");
            parts.Add($"Fans={f1}/{f2}");
            if (!string.IsNullOrEmpty(batR)) parts.Add($"Batt={batR}W (AC={ac})");
            if (!string.IsNullOrEmpty(throt) && throt != "None") parts.Add($"Flags={throt}");
            result.Add(string.Join(" | ", parts));
        }

        return result;
    }

    public static ForensicsSnapshot InspectForensics(string logsDir, int currentPid, bool isAdmin, int tailRows = 5)
    {
        if (!string.IsNullOrWhiteSpace(logsDir))
            Directory.CreateDirectory(logsDir);

        string ackPath = Path.Combine(logsDir, "last-ack-kp41.txt");
        string sessionPath = Path.Combine(logsDir, "last-session.json");
        long? ackedRecordId = TryReadAckRecordId(ackPath);
        LoggingSessionMarker? marker = TryReadSessionMarker(sessionPath);

        var (latestRealKp41, eventLogReadable, eventLogNote) = QueryLatestRealKp41WithStatus();
        bool unclosedLog = marker is { CleanStop: false } && !string.IsNullOrEmpty(marker.CsvPath) && File.Exists(marker.CsvPath);
        if (!ackedRecordId.HasValue && latestRealKp41.HasValue)
        {
            bool recentCrash = (DateTime.Now - latestRealKp41.Value.TimeLocal).TotalHours <= 12.0;
            if (!unclosedLog && !recentCrash)
            {
                WriteAckRecordId(ackPath, latestRealKp41.Value.RecordId);
                ackedRecordId = latestRealKp41.Value.RecordId;
            }
        }
        bool newKp41 = latestRealKp41.HasValue && (!ackedRecordId.HasValue || latestRealKp41.Value.RecordId > ackedRecordId.Value);

        var staleStates = WatchdogProtocol.FindStaleUnrecoveredStates(logsDir, currentPid);
        var staleFiles = staleStates.Select(s => Path.GetFileName(s.StatePath)).ToList();

        string? csvPath = ResolveSessionCsv(logsDir, marker, latestRealKp41?.TimeLocal);
        IReadOnlyList<string> lastRows = !string.IsNullOrEmpty(csvPath) && File.Exists(csvPath)
            ? ParseLastCsvRows(csvPath, tailRows)
            : [];

        var limits = new List<string>();
        if (!isAdmin)
        {
            limits.Add("EC WMI sensors & fan flags cannot be read without Administrator.");
            limits.Add("Stale watchdog hardware failsafe restore requires Administrator.");
            limits.Add("Managed power plan cap inspection/scrubbing requires Administrator.");
        }
        if (!eventLogReadable)
        {
            limits.Add($"System Event Log (Kernel-Power 41) unavailable: {eventLogNote}");
        }

        bool detected = newKp41 || unclosedLog || staleFiles.Count > 0;
        string headline = newKp41
            ? $"Unclean shutdown detected (KP-41 {latestRealKp41!.Value.TimeLocal:yyyy-MM-dd HH:mm:ss}, BugCheck={latestRealKp41.Value.BugcheckCode}, Rec={latestRealKp41.Value.RecordId})."
            : (staleFiles.Count > 0
                ? $"{staleFiles.Count} stale unrecovered watchdog state file(s) found."
                : (unclosedLog
                    ? $"Previous logging session ended without Stop ({Path.GetFileName(csvPath)})."
                    : "No new unclean shutdown or stale watchdog state detected."));

        return new ForensicsSnapshot(
            UncleanShutdownDetected: detected,
            Kp41RecordId: latestRealKp41?.RecordId,
            Kp41TimeLocal: latestRealKp41?.TimeLocal,
            BugcheckCode: latestRealKp41?.BugcheckCode ?? 0,
            EventLogReadable: eventLogReadable,
            EventLogStatusNote: eventLogNote,
            StaleWatchdogCount: staleFiles.Count,
            StaleWatchdogFiles: staleFiles,
            SessionCsvPath: csvPath,
            LastRowSummaries: lastRows,
            NonAdminLimitations: limits,
            Headline: headline);
    }

    private static (long RecordId, DateTime TimeLocal, int BugcheckCode)? QueryLatestRealKp41() =>
        QueryLatestRealKp41WithStatus().Event;

    private static ((long RecordId, DateTime TimeLocal, int BugcheckCode)? Event, bool Readable, string StatusNote) QueryLatestRealKp41WithStatus()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(
                "wevtutil",
                "qe System /q:\"*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=41)]]\" /c:30 /rd:true /f:xml")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            });
            if (proc == null) return (null, false, "Failed to start wevtutil.");
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            if (!proc.WaitForExit(5000))
            {
                try { proc.Kill(); } catch { /* ignore */ }
                return (null, false, "wevtutil timed out after 5 s.");
            }
            if (proc.ExitCode != 0)
            {
                string err = string.IsNullOrWhiteSpace(stderr) ? $"exit code {proc.ExitCode}" : stderr.Trim();
                return (null, false, err);
            }
            if (string.IsNullOrWhiteSpace(stdout))
                return (null, true, "Event Log readable — 0 Kernel-Power 41 events in last 30.");

            XDocument doc = XDocument.Parse($"<Events>{stdout}</Events>");
            foreach (XElement ev in doc.Root!.Elements())
            {
                XNamespace ns = ev.Name.Namespace;
                var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (XElement d in ev.Descendants(ns + "Data"))
                {
                    string? name = d.Attribute("Name")?.Value;
                    if (!string.IsNullOrEmpty(name))
                        data[name] = d.Value;
                }

                _ = int.TryParse(data.GetValueOrDefault("SleepInProgress"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int sleepInProg);
                _ = long.TryParse(data.GetValueOrDefault("BootAppStatus"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long bootAppStatus);
                if (!IsRealUncleanShutdown(sleepInProg, bootAppStatus))
                    continue;

                _ = int.TryParse(data.GetValueOrDefault("BugcheckCode"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int bugcheck);
                long recId = long.TryParse(ev.Element(ns + "System")?.Element(ns + "EventRecordID")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedId)
                    ? parsedId
                    : 0;
                string? timeAttr = ev.Element(ns + "System")?.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value;
                DateTime localTime = DateTime.TryParse(timeAttr, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime parsedUtc)
                    ? parsedUtc.ToLocalTime()
                    : DateTime.Now;

                return ((recId, localTime, bugcheck), true, $"Event Log readable (latest real KP-41: {localTime:yyyy-MM-dd HH:mm:ss}, Rec={recId}).");
            }
            return (null, true, "Event Log readable — no real KP-41 events (Fast Startup false alarms excluded).");
        }
        catch (Exception ex)
        {
            return (null, false, ex.Message);
        }
    }

    private static string? ResolveSessionCsv(string logsDir, LoggingSessionMarker? marker, DateTime? kp41TimeLocal)
    {
        if (marker is { CleanStop: false } && File.Exists(marker.CsvPath))
            return marker.CsvPath;

        if (!Directory.Exists(logsDir))
            return null;

        IEnumerable<FileInfo> files = new DirectoryInfo(logsDir)
            .GetFiles("telemetry-*.csv")
            .OrderByDescending(f => f.LastWriteTime);

        foreach (FileInfo f in files)
        {
            if (!kp41TimeLocal.HasValue)
                return f.FullName;

            if (f.LastWriteTime <= kp41TimeLocal.Value.AddMinutes(1) &&
                (kp41TimeLocal.Value - f.LastWriteTime).TotalHours <= 12)
                return f.FullName;
        }

        return files.FirstOrDefault()?.FullName;
    }

    private static long? TryReadAckRecordId(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            string raw = File.ReadAllText(path, Encoding.UTF8).Trim();
            return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long id) ? id : null;
        }
        catch
        {
            return null;
        }
    }

    private static void WriteAckRecordId(string path, long id)
    {
        try
        {
            File.WriteAllText(path, id.ToString(CultureInfo.InvariantCulture), new UTF8Encoding(false));
        }
        catch { /* ignore */ }
    }

    private static LoggingSessionMarker? TryReadSessionMarker(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            return JsonSerializer.Deserialize<LoggingSessionMarker>(json);
        }
        catch
        {
            return null;
        }
    }
}
