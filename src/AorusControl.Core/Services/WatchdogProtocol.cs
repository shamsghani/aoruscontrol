using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AorusControl.Core.Services;

public sealed record WatchdogState
{
    public int ParentPid { get; init; }
    public DateTime CreatedUtc { get; init; }
    public bool CleanExit { get; init; }
    public int BaselineFixedFanStatus { get; init; }
    public int BaselineAutoFanStatus { get; init; }
    public int BaselineStepFanStatus { get; init; }
    public int BaselineNvThermalTarget { get; init; }
    public string? OriginalPowerPlanGuid { get; init; }
    public bool GpuClocksLocked { get; init; }
    public int? OriginalGpuPowerLimitWatts { get; init; }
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
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        File.Move(tmp, path, overwrite: true);
    }

    public static WatchdogState? LoadState(string path)
    {
        if (!File.Exists(path))
            return null;

        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var sr = new StreamReader(fs, Encoding.UTF8);
                string json = sr.ReadToEnd();
                return JsonSerializer.Deserialize<WatchdogState>(json, JsonOptions);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 2)
            {
                Thread.Sleep(25);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return null;
            }
        }

        return null;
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
                using var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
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
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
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
