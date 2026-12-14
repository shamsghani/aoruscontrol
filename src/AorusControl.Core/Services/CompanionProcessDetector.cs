using System.Diagnostics;

namespace AorusControl.Core.Services;

public sealed record CompanionAppsStatus(
    bool GccRunning,
    bool AutoPowerPlanRunning,
    bool AfterburnerRunning)
{
    public string FormatSummary() =>
        $"GCC={(GccRunning ? 1 : 0)};AutoPowerPlan={(AutoPowerPlanRunning ? 1 : 0)};Afterburner={(AfterburnerRunning ? 1 : 0)}";

    public static CompanionAppsStatus? ParseSummary(string? summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
            return null;

        bool? gcc = null;
        bool? app = null;
        bool? ab = null;

        foreach (string part in summary.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=');
            if (eq <= 0 || eq >= part.Length - 1) continue;
            string key = part[..eq].Trim();
            string val = part[(eq + 1)..].Trim();
            bool? flag = val == "1" ? true : (val == "0" ? false : null);
            if (!flag.HasValue) continue;

            if (key.Equals("GCC", StringComparison.OrdinalIgnoreCase)) gcc = flag;
            else if (key.Equals("AutoPowerPlan", StringComparison.OrdinalIgnoreCase)) app = flag;
            else if (key.Equals("Afterburner", StringComparison.OrdinalIgnoreCase)) ab = flag;
        }

        if (!gcc.HasValue && !app.HasValue && !ab.HasValue)
            return null;

        return new CompanionAppsStatus(gcc ?? false, app ?? false, ab ?? false);
    }
}

/// <summary>
/// Read-only detector for companion tools (Gigabyte Control Center, AutoPowerPlan, MSI Afterburner)
/// using exact process name matching so unrelated services like OneApp.IGCC.WinService never false-match.
/// </summary>
public sealed class CompanionProcessDetector
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(5);

    private readonly object _sync = new();
    private DateTime _lastPollUtc = DateTime.MinValue;
    private CompanionAppsStatus _cached = new(false, false, false);

    public CompanionAppsStatus GetSnapshot(DateTime? nowUtc = null)
    {
        DateTime now = nowUtc ?? DateTime.UtcNow;
        lock (_sync)
        {
            if ((now - _lastPollUtc) < CacheTtl)
                return _cached;

            _lastPollUtc = now;
            try
            {
                Process[] procs = Process.GetProcesses();
                var names = new List<string>(procs.Length);
                foreach (Process p in procs)
                {
                    try
                    {
                        names.Add(p.ProcessName);
                    }
                    catch
                    {
                        // ignore exited or restricted processes
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
                _cached = DetectFromProcessNames(names);
            }
            catch
            {
                // keep last known snapshot on transient enumeration failure
            }

            return _cached;
        }
    }

    public static CompanionAppsStatus DetectFromProcessNames(IEnumerable<string> processNames)
    {
        bool gcc = false;
        bool autoPowerPlan = false;
        bool afterburner = false;

        foreach (string rawName in processNames)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                continue;

            string name = rawName.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                name = name[..^4];

            // Exact match so Intel's OneApp.IGCC.WinService never false-matches "GCC"
            if (name.Equals("GCC", StringComparison.OrdinalIgnoreCase)
                || name.Equals("GigabyteControlCenter", StringComparison.OrdinalIgnoreCase)
                || name.Equals("GbtControlCenter", StringComparison.OrdinalIgnoreCase))
            {
                gcc = true;
            }
            else if (name.Equals("AutoPowerPlan", StringComparison.OrdinalIgnoreCase))
            {
                autoPowerPlan = true;
            }
            else if (name.Equals("MSIAfterburner", StringComparison.OrdinalIgnoreCase))
            {
                afterburner = true;
            }
        }

        return new CompanionAppsStatus(gcc, autoPowerPlan, afterburner);
    }
}
