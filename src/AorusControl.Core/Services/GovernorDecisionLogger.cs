using System.Globalization;
using System.Text;
using AorusControl.Core.Models;

namespace AorusControl.Core.Services;

/// <summary>
/// Crash-resilient UTF-8 (no BOM) log of Temperature Governor state transitions and intended actions.
/// </summary>
public sealed class GovernorDecisionLogger : IDisposable
{
    private StreamWriter? _writer;
    private readonly object _sync = new();
    private DateTime _lastHeartbeatUtc = DateTime.MinValue;
    private int _horizonSec = 10;

    public string? FilePath { get; private set; }
    public int EntryCount { get; private set; }

    public bool IsLogging
    {
        get
        {
            lock (_sync) return _writer != null;
        }
    }

    public void Start(string filePath, GovernorConfig config)
    {
        lock (_sync)
        {
            StopInternal();

            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read);
            _writer = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            _horizonSec = config.ProjectionHorizonSec;
            _writer.WriteLine($"AORUS 16X ASG -- Temperature Governor Log ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
            _writer.WriteLine($"Mode: {(config.LogOnly ? "LOG-ONLY (NO WRITES)" : "ACTIVE")}");
            _writer.WriteLine($"CPU Thresholds: Warn>{config.CpuWarnC}C, Clamp>{config.CpuClampC}C, StepDown<{config.CpuStepDownC}C (i7-14650HX TjMax=100C)");
            _writer.WriteLine($"GPU Thresholds: Warn>{config.GpuWarnC}C, Clamp>{config.GpuClampC}C, StepDown<{config.GpuStepDownC}C (RTX 4070 ThermalLimit=87C)");
            _writer.WriteLine($"Timings: Window={config.TrendWindowSec}s, Horizon={config.ProjectionHorizonSec}s, Arm={config.CpuPredictiveArmTempC}/{config.GpuPredictiveArmTempC}C, WarnToClamp={config.WarnToClampRiseSec}s, StepDownHold={config.StepDownHoldSec}s, MissingFault={config.MissingReadFaultSec}s, StuckFault={config.StuckActiveFaultSec}s (nominal plus up to one poll interval; indepTemp>={config.StuckIndependentTempDeltaC:F1}C or indepPwr>={config.StuckIndependentPowerDeltaW:F0}W)");
            _writer.WriteLine(new string('-', 100));
            _writer.Flush();

            FilePath = filePath;
            EntryCount = 0;
            _lastHeartbeatUtc = DateTime.MinValue;
        }
    }

    public void WriteIfRelevant(GovernorEvaluation eval, EcTelemetry ec, GpuTelemetry gpu)
    {
        lock (_sync)
        {
            if (_writer == null) return;

            bool isNonNormal = eval.State != GovernorState.Normal;
            bool heartbeatDue = isNonNormal && (eval.TimestampUtc - _lastHeartbeatUtc).TotalSeconds >= 30;

            if (!eval.StateChanged && (eval.IntendedAction == GovernorAction.None || eval.State == GovernorState.SensorFault) && !heartbeatDue)
                return;

            if (heartbeatDue)
                _lastHeartbeatUtc = eval.TimestampUtc;

            string ts = eval.TimestampLocal.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            string cpuStr = $"CPU raw={FmtInt(eval.Cpu.RawTempC)} filt={FmtDbl(eval.Cpu.FilteredTempC)} slope={FmtSlope(eval.Cpu.SlopeCPerSec)} p{_horizonSec}={FmtDbl(eval.Cpu.ProjectedTempC)}";
            string gpuStr = eval.GpuAsleep
                ? "GPU=ASLEEP"
                : $"GPU raw={FmtInt(eval.Gpu.RawTempC)} filt={FmtDbl(eval.Gpu.FilteredTempC)} slope={FmtSlope(eval.Gpu.SlopeCPerSec)} p{_horizonSec}={FmtDbl(eval.Gpu.ProjectedTempC)} pwr={FmtDbl(gpu.PowerWatts)}W";
            string fanStr = $"Fans={FmtInt(ec.Fan1Rpm)}/{FmtInt(ec.Fan2Rpm)}RPM";

            string tag = eval.StateChanged ? "TRANSITION" : "HEARTBEAT";
            _writer.WriteLine($"[{ts}] [{tag}] Pwr={eval.PowerSourceLabel} | {eval.PreviousState} -> {eval.State} | {eval.ActionSummary} | {eval.Reason} | {cpuStr} | {gpuStr} | {fanStr}");
            _writer.Flush();
            EntryCount++;
        }
    }

    public void WriteModeChange(bool armed) =>
        WriteExecutionNote($"Mode switched -> {(armed ? "ACTIVE (ACTIONS ARMED)" : "LOG-ONLY (NO WRITES)")}");

    public void WriteExecutionNote(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        lock (_sync)
        {
            if (_writer == null) return;
            string ts = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            _writer.WriteLine($"[{ts}] [EXEC] {message}");
            _writer.Flush();
            EntryCount++;
        }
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
                _writer.WriteLine($"Stopped at {DateTime.Now:yyyy-MM-dd HH:mm:ss}. Entries={EntryCount}");
                _writer.Flush();
            }
            catch { /* ignore */ }
            _writer.Dispose();
            _writer = null;
        }
    }

    private static string FmtInt(int? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "--";
    private static string FmtDbl(double? v) => v.HasValue ? v.Value.ToString("F1", CultureInfo.InvariantCulture) : "--";
    private static string FmtSlope(double? v) => v.HasValue ? v.Value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) : "--";

    public void Dispose() => Stop();
}
