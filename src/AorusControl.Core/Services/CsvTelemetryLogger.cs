using System.Globalization;
using System.Text;
using System.Text.Json;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

public sealed record LoggingSessionMarker(string CsvPath, DateTime StartedUtc, bool CleanStop, int Pid);

/// <summary>
/// Crash-resilient UTF-8 (no BOM) CSV logger using WriteThrough + OS disk flush on every row.
/// </summary>
public sealed class CsvTelemetryLogger : IDisposable
{
    private static readonly JsonSerializerOptions MarkerJsonOpts = new() { WriteIndented = true };

    private static readonly string[] HeaderColumns =
    [
        "timestamp_local",
        "cpu_temp_c",
        "gpu_temp_ec_c",
        "gpu_temp_nvml_c",
        "gpu_power_w",
        "gpu_limit_w",
        "gpu_clock_mhz",
        "gpu_mem_clock_mhz",
        "gpu_pstate",
        "gpu_util_pct",
        "gpu_throttle",
        "fan1_rpm",
        "fan2_rpm",
        "cpu_duty_raw",
        "cpu_duty_pct",
        "gpu_duty_raw",
        "gpu_duty_pct",
        "inferred_fan_mode",
        "auto_fan",
        "fixed_fan",
        "step_fan",
        "nv_thermal_target",
        "dynamic_boost",
        "whisper_mode",
        "ai_boost",
        "turbo_mode",
        "thermal1_c",
        "thermal2_c",
        "thermal3_c",
        "power_plan",
        "on_ac",
        "battery_pct",
        "battery_charging",
        "battery_discharging",
        "battery_rate_w",
        "battery_rem_mwh",
        "ac_battery_drain",
        "pcore_max_mhz",
        "pcore_avg_mhz",
        "ecore_max_mhz",
        "ecore_avg_mhz",
        "per_core_mhz",
        "hwinfo_avail",
        "hwinfo_cpu_pkg_c",
        "hwinfo_core_max_c",
        "hwinfo_cpu_pkg_w",
        "hwinfo_gpu_hotspot_c",
        "hwinfo_throttle_flags",
        "guard_state",
        "guard_message",
        "gov_state",
        "gov_action",
        "cpu_filt_c",
        "cpu_slope_cs",
        "cpu_proj15_c",
        "gpu_filt_c",
        "gpu_slope_cs",
        "gpu_proj15_c",
        "event_mark",
        "hwinfo_aux_temps",
        "running_apps",
        "hwinfo_gpu_mem_junc_c",
        "gov_armed",
        "guard_tier"
    ];

    private FileStream? _fileStream;
    private StreamWriter? _writer;
    private LoggingSessionMarker? _sessionMarker;
    private string? _sessionMarkerPath;
    private readonly object _sync = new();

    public string? FilePath { get; private set; }
    public int RowCount { get; private set; }
    public bool IsLogging
    {
        get
        {
            lock (_sync) return _writer != null;
        }
    }

    public static string HeaderLine => string.Join(",", HeaderColumns);

    public void Start(string filePath, bool trackSessionMarker = true)
    {
        lock (_sync)
        {
            StopInternal();

            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            bool writeHeader = !File.Exists(filePath) || new FileInfo(filePath).Length == 0;
            try
            {
                _fileStream = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.Read, 4096, FileOptions.WriteThrough);
            }
            catch
            {
                _fileStream = new FileStream(filePath, FileMode.Append, FileAccess.Write, FileShare.Read);
            }

            _writer = new StreamWriter(_fileStream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            if (writeHeader)
            {
                _writer.WriteLine(HeaderLine);
                _writer.Flush();
                try { _fileStream.Flush(flushToDisk: true); } catch { /* ignore */ }
            }

            FilePath = filePath;
            RowCount = 0;

            if (trackSessionMarker && !string.IsNullOrWhiteSpace(dir))
            {
                _sessionMarkerPath = Path.Combine(dir, "last-session.json");
                _sessionMarker = new LoggingSessionMarker(filePath, DateTime.UtcNow, CleanStop: false, Environment.ProcessId);
                WriteSessionMarker(_sessionMarkerPath, _sessionMarker);
            }
            else
            {
                _sessionMarkerPath = null;
                _sessionMarker = null;
            }
        }
    }

    public void Write(TelemetrySnapshot s)
    {
        lock (_sync)
        {
            if (_writer == null) return;

            string line = FormatRow(s);
            _writer.WriteLine(line);
            _writer.Flush();
            try { _fileStream?.Flush(flushToDisk: true); } catch { /* ignore */ }
            RowCount++;
        }
    }

    public static string FormatRow(TelemetrySnapshot s)
    {
        string perCoreStr = s.CpuClocks.PerCoreMHz.Length > 0
            ? string.Join(";", s.CpuClocks.PerCoreMHz)
            : "";

        var fields = new string[]
        {
            s.TimestampLocal.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
            Fmt(s.Ec.CpuTempC),
            Fmt(s.Ec.GpuTempC),
            Fmt(s.Gpu.TempC),
            Fmt(s.Gpu.PowerWatts),
            Fmt(s.Gpu.EnforcedPowerLimitWatts),
            Fmt(s.Gpu.GraphicsClockMHz),
            Fmt(s.Gpu.MemoryClockMHz),
            s.Gpu.PState.HasValue ? $"P{s.Gpu.PState.Value}" : "",
            Fmt(s.Gpu.GpuUtilPct),
            CsvEscape(s.Gpu.ThrottleReasonsSummary),
            Fmt(s.Ec.Fan1Rpm),
            Fmt(s.Ec.Fan2Rpm),
            Fmt(s.Ec.CpuFanDutyRaw),
            Fmt(s.Ec.CpuFanDutyPct),
            Fmt(s.Ec.GpuFanDutyRaw),
            Fmt(s.Ec.GpuFanDutyPct),
            CsvEscape(s.Ec.InferredFanMode),
            Fmt(s.Ec.AutoFanStatus),
            Fmt(s.Ec.FixedFanStatus),
            Fmt(s.Ec.StepFanStatus),
            Fmt(s.Ec.NvThermalTarget),
            Fmt(s.Ec.DynamicBoostStatus),
            Fmt(s.Ec.WhisperMode),
            Fmt(s.Ec.AiBoostStatus),
            Fmt(s.Ec.TurboMode),
            Fmt(s.Ec.Thermal1C),
            Fmt(s.Ec.Thermal2C),
            Fmt(s.Ec.Thermal3C),
            CsvEscape(s.Power.ActivePlanName),
            FmtBool(s.Power.OnAcPower),
            Fmt(s.Power.BatteryPercent),
            FmtBool(s.Power.BatteryCharging),
            FmtBool(s.Power.BatteryDischarging),
            Fmt(s.Power.BatteryRateWatts),
            Fmt(s.Power.BatteryRemainingMWh),
            s.Power.IsDrainingOnAc ? "1" : "0",
            Fmt(s.CpuClocks.PcoreMaxMHz),
            Fmt(s.CpuClocks.PcoreAvgMHz),
            Fmt(s.CpuClocks.EcoreMaxMHz),
            Fmt(s.CpuClocks.EcoreAvgMHz),
            CsvEscape(perCoreStr),
            s.Hwinfo.IsAvailable ? "1" : "0",
            Fmt1(s.Hwinfo.CpuPackageTempC),
            Fmt1(s.Hwinfo.CoreMaxTempC),
            Fmt(s.Hwinfo.CpuPackagePowerW),
            Fmt1(s.Hwinfo.GpuHotspotTempC),
            CsvEscape(s.Hwinfo.ThrottleSummary),
            s.GuardState.ToString(),
            CsvEscape(s.GuardMessage),
            s.Governor?.State.ToString() ?? "",
            s.Governor?.IntendedAction.ToString() ?? "",
            Fmt(s.Governor?.Cpu.FilteredTempC),
            Fmt(s.Governor?.Cpu.SlopeCPerSec),
            Fmt(s.Governor?.Cpu.ProjectedTempC),
            Fmt(s.Governor?.Gpu.FilteredTempC),
            Fmt(s.Governor?.Gpu.SlopeCPerSec),
            Fmt(s.Governor?.Gpu.ProjectedTempC),
            CsvEscape(s.EventMark),
            CsvEscape(s.Hwinfo.AuxTempsSummary),
            CsvEscape(s.CompanionApps?.FormatSummary()),
            Fmt1(s.Hwinfo.GpuMemoryJunctionTempC),
            s.GovernorArmed ? "1" : "0",
            CsvEscape(s.GuardTier)
        };
        return string.Join(",", fields);
    }

    public void Stop()
    {
        lock (_sync)
        {
            StopInternal();
        }
    }

    private void StopInternal()
    {
        if (_writer != null)
        {
            try
            {
                _writer.Flush();
                _fileStream?.Flush(flushToDisk: true);
            }
            catch { /* ignore */ }
            _writer.Dispose();
            _writer = null;
            _fileStream = null;
        }

        if (_sessionMarker != null && !string.IsNullOrWhiteSpace(_sessionMarkerPath))
        {
            WriteSessionMarker(_sessionMarkerPath, _sessionMarker with { CleanStop = true });
            _sessionMarker = null;
        }
    }

    private static void WriteSessionMarker(string path, LoggingSessionMarker marker)
    {
        try
        {
            string json = JsonSerializer.Serialize(marker, MarkerJsonOpts);
            File.WriteAllText(path, json, new UTF8Encoding(false));
        }
        catch
        {
            // best-effort marker update
        }
    }

    private static string FmtBool(bool? val) => val.HasValue ? (val.Value ? "1" : "0") : "";
    private static string Fmt(int? val) => val?.ToString(CultureInfo.InvariantCulture) ?? "";
    private static string Fmt1(double? val) => val?.ToString("F1", CultureInfo.InvariantCulture) ?? "";
    private static string Fmt(double? val) => val?.ToString("F2", CultureInfo.InvariantCulture) ?? "";

    private static string CsvEscape(string? val)
    {
        if (string.IsNullOrEmpty(val)) return "";
        if (val.Contains(',') || val.Contains('"') || val.Contains('\n') || val.Contains('\r'))
            return "\"" + val.Replace("\"", "\"\"") + "\"";
        return val;
    }

    public void Dispose() => Stop();
}
