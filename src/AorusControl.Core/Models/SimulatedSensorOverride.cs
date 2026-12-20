namespace AorusControl.Core.Models;

/// <summary>
/// Injectable temperature/fault override for Stage 5b idle verification.
/// Applies ONLY to TemperatureGovernor inputs; real ThermalGuard cutoffs and
/// external fan-state checks always observe un-mocked hardware telemetry.
/// </summary>
public sealed record SimulatedSensorOverride
{
    public bool Enabled { get; init; }
    public int? CpuTempC { get; init; }
    public int? GpuTempC { get; init; }
    public bool SimulateMissingCpu { get; init; }
    public bool SimulateMissingGpu { get; init; }
    public bool SimulateFreeze { get; init; }

    private static int? ApplyPulse(int? tempC, bool pulse)
    {
        if (!tempC.HasValue || !pulse) return tempC;
        int v = tempC.Value;
        return v >= 80 ? v + 1 : v - 1;
    }

    public (EcTelemetry GovEc, GpuTelemetry GovGpu, HwinfoTelemetry? GovHwinfo) ApplyForGovernor(
        EcTelemetry realEc,
        GpuTelemetry realGpu,
        HwinfoTelemetry? realHwinfo,
        int tickIndex = 0)
    {
        if (!Enabled)
            return (realEc, realGpu, realHwinfo);

        bool pulse = !SimulateFreeze && (tickIndex % 4 == 2);

        int? simCpu = SimulateMissingCpu
            ? null
            : (SimulateFreeze ? (CpuTempC ?? 76) : ApplyPulse(CpuTempC ?? realEc.CpuTempC, pulse));
        int? simGpu = SimulateMissingGpu
            ? null
            : (SimulateFreeze ? (GpuTempC ?? 76) : ApplyPulse(GpuTempC ?? realEc.GpuTempC ?? realGpu.TempC, pulse));

        EcTelemetry govEc = realEc with
        {
            IsAvailable = !SimulateMissingCpu || realEc.IsAvailable,
            CpuTempC = simCpu,
            GpuTempC = SimulateMissingGpu ? null : simGpu,
            GpuTempSleeping = false,
            Fan1Rpm = SimulateFreeze ? 3400 : realEc.Fan1Rpm,
            Fan2Rpm = SimulateFreeze ? 3200 : realEc.Fan2Rpm
        };

        GpuTelemetry govGpu = SimulateMissingGpu
            ? new GpuTelemetry { IsAvailable = false, Error = "Simulated missing GPU sensor" }
            : realGpu with
            {
                IsAvailable = true,
                TempC = simGpu,
                PowerWatts = SimulateFreeze
                    ? 30.0 + Math.Min(65.0, tickIndex * 2.5)
                    : (realGpu.PowerWatts ?? (simGpu >= 70 ? 65.0 : 12.0))
            };

        HwinfoTelemetry? govHwinfo = realHwinfo;
        if (SimulateMissingCpu)
        {
            govHwinfo = null;
        }
        else if (SimulateFreeze)
        {
            int cpuBase = simCpu ?? 76;
            int gpuBase = simGpu ?? 76;
            double delta = Math.Min(8.0, tickIndex * 0.3);
            govHwinfo = new HwinfoTelemetry
            {
                IsAvailable = true,
                CpuPackageTempC = cpuBase + delta,
                CoreMaxTempC = cpuBase + delta,
                CpuPackagePowerW = 25.0 + Math.Min(40.0, tickIndex * 1.5),
                GpuHotspotTempC = gpuBase + 6.0 + delta
            };
        }
        else if (CpuTempC.HasValue && simCpu.HasValue && realHwinfo is { IsAvailable: true })
        {
            // Align HWiNFO package reading when simulating high CPU temperatures at idle
            // so divergence check does not misfire during sustained hold tests.
            govHwinfo = realHwinfo with
            {
                CpuPackageTempC = simCpu.Value,
                CoreMaxTempC = simCpu.Value
            };
        }

        return (govEc, govGpu, govHwinfo);
    }
}
