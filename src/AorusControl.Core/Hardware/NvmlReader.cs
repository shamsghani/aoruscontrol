using System.Runtime.InteropServices;
using System.Text;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.Core.Hardware;

/// <summary>
/// Read-only NVIDIA GPU telemetry reader using nvml.dll via P/Invoke.
/// </summary>
public sealed class NvmlReader : IDisposable
{
    private const int NvmlSuccess = 0;
    private const int NvmlTemperatureGpu = 0;
    private const int NvmlClockGraphics = 0;
    private const int NvmlClockMem = 2;

    private bool _initialized;
    private IntPtr _device;
    private string? _deviceName;
    private string? _initError;
    private bool _useLegacyThrottleFn;
    private bool _throttleUnsupported;
    private long _filteredPowerOutlierCount;
    private bool _disposed;

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlInit_v2")]
    private static extern int NvmlInitV2();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlShutdown")]
    private static extern int NvmlShutdown();

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    private static extern int NvmlDeviceGetHandleByIndexV2(uint index, out IntPtr device);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetName", CharSet = CharSet.Ansi)]
    private static extern int NvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetTemperature")]
    private static extern int NvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetPowerUsage")]
    private static extern int NvmlDeviceGetPowerUsage(IntPtr device, out uint powerMilliwatts);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetEnforcedPowerLimit")]
    private static extern int NvmlDeviceGetEnforcedPowerLimit(IntPtr device, out uint limitMilliwatts);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetClockInfo")]
    private static extern int NvmlDeviceGetClockInfo(IntPtr device, int clockType, out uint clockMHz);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetPerformanceState")]
    private static extern int NvmlDeviceGetPerformanceState(IntPtr device, out int pState);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetUtilizationRates")]
    private static extern int NvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetCurrentClocksEventReasons")]
    private static extern int NvmlDeviceGetCurrentClocksEventReasons(IntPtr device, out ulong clocksEventReasons);

    [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "nvmlDeviceGetCurrentClocksThrottleReasons")]
    private static extern int NvmlDeviceGetCurrentClocksThrottleReasons(IntPtr device, out ulong clocksThrottleReasons);

    public GpuTelemetry ReadSnapshot()
    {
        if (_disposed)
            return new GpuTelemetry { IsAvailable = false, Error = "NVML reader disposed" };

        if (!EnsureInitialized())
        {
            return new GpuTelemetry
            {
                IsAvailable = false,
                Error = _initError ?? "NVML unavailable"
            };
        }

        int? rawTempC = NvmlDeviceGetTemperature(_device, NvmlTemperatureGpu, out uint rawTemp) == NvmlSuccess
            ? (int)rawTemp
            : null;
        int? tempC = TelemetrySanity.SanitizeTempC(rawTempC);

        double? rawPowerW = NvmlDeviceGetPowerUsage(_device, out uint rawPowerMw) == NvmlSuccess
            ? Math.Round(rawPowerMw / 1000.0, 2)
            : null;
        double? powerW = TelemetrySanity.SanitizeGpuPowerWatts(rawPowerW, out double? rejectedPowerW);
        if (rejectedPowerW.HasValue)
            _filteredPowerOutlierCount++;

        double? rawLimitW = NvmlDeviceGetEnforcedPowerLimit(_device, out uint rawLimitMw) == NvmlSuccess
            ? Math.Round(rawLimitMw / 1000.0, 2)
            : null;
        double? limitW = TelemetrySanity.SanitizePowerLimitWatts(rawLimitW);

        int? gfxClock = NvmlDeviceGetClockInfo(_device, NvmlClockGraphics, out uint rawGfx) == NvmlSuccess
            ? (int)rawGfx
            : null;

        int? memClock = NvmlDeviceGetClockInfo(_device, NvmlClockMem, out uint rawMem) == NvmlSuccess
            ? (int)rawMem
            : null;

        int? pstate = NvmlDeviceGetPerformanceState(_device, out int rawPstate) == NvmlSuccess
            ? rawPstate
            : null;

        int? gpuUtil = null;
        int? memUtil = null;
        if (NvmlDeviceGetUtilizationRates(_device, out NvmlUtilization util) == NvmlSuccess)
        {
            gpuUtil = (int)util.Gpu;
            memUtil = (int)util.Memory;
        }

        ulong? throttleMask = ReadThrottleReasons();

        return new GpuTelemetry
        {
            IsAvailable = true,
            Name = _deviceName,
            TempC = tempC,
            PowerWatts = powerW,
            RejectedPowerWatts = rejectedPowerW,
            FilteredPowerOutlierCount = _filteredPowerOutlierCount,
            EnforcedPowerLimitWatts = limitW,
            GraphicsClockMHz = gfxClock,
            MemoryClockMHz = memClock,
            PState = pstate,
            GpuUtilPct = gpuUtil,
            MemUtilPct = memUtil,
            ThrottleReasonsHex = throttleMask.HasValue ? $"0x{throttleMask.Value:X}" : null,
            ThrottleReasonsSummary = throttleMask.HasValue ? FormatThrottleMask(throttleMask.Value) : null
        };
    }

    public static string FormatThrottleMask(ulong mask)
    {
        if (mask == 0) return "None";

        var parts = new List<string>();
        if ((mask & 0x001) != 0) parts.Add("GpuIdle");
        if ((mask & 0x002) != 0) parts.Add("AppClock");
        if ((mask & 0x004) != 0) parts.Add("SwPowerCap");
        if ((mask & 0x008) != 0) parts.Add("HwSlowdown");
        if ((mask & 0x010) != 0) parts.Add("SyncBoost");
        if ((mask & 0x020) != 0) parts.Add("SwThermal");
        if ((mask & 0x040) != 0) parts.Add("HwThermal");
        if ((mask & 0x080) != 0) parts.Add("HwPowerBrake");
        if ((mask & 0x100) != 0) parts.Add("DisplayClock");

        ulong unknown = mask & ~0x1FFUL;
        if (unknown != 0) parts.Add($"Unknown(0x{unknown:X})");

        return parts.Count > 0 ? string.Join("|", parts) : $"Unknown(0x{mask:X})";
    }

    private ulong? ReadThrottleReasons()
    {
        if (_throttleUnsupported) return null;

        try
        {
            int rc = _useLegacyThrottleFn
                ? NvmlDeviceGetCurrentClocksThrottleReasons(_device, out ulong mask)
                : NvmlDeviceGetCurrentClocksEventReasons(_device, out mask);

            if (rc == NvmlSuccess) return mask;

            // Try fallback if event reasons isn't supported at runtime
            if (!_useLegacyThrottleFn)
            {
                _useLegacyThrottleFn = true;
                if (NvmlDeviceGetCurrentClocksThrottleReasons(_device, out ulong legacyMask) == NvmlSuccess)
                    return legacyMask;
            }

            const int NvmlErrorNotSupported = 3;
            if (rc == NvmlErrorNotSupported)
                _throttleUnsupported = true;
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            if (!_useLegacyThrottleFn)
            {
                _useLegacyThrottleFn = true;
                return ReadThrottleReasons();
            }
            _throttleUnsupported = true;
            return null;
        }
    }

    private bool EnsureInitialized()
    {
        if (_initialized && _device != IntPtr.Zero)
            return true;

        try
        {
            if (!_initialized)
            {
                int rcInit = NvmlInitV2();
                if (rcInit != NvmlSuccess)
                {
                    _initError = $"nvmlInit_v2 failed (code {rcInit})";
                    return false;
                }
                _initialized = true;
            }

            int rc = NvmlDeviceGetHandleByIndexV2(0, out _device);
            if (rc != NvmlSuccess || _device == IntPtr.Zero)
            {
                _initError = $"nvmlDeviceGetHandleByIndex_v2(0) failed (code {rc})";
                return false;
            }

            var sb = new StringBuilder(96);
            if (NvmlDeviceGetName(_device, sb, (uint)sb.Capacity) == NvmlSuccess)
                _deviceName = sb.ToString();

            _initError = null;
            return true;
        }
        catch (DllNotFoundException)
        {
            _initError = "nvml.dll not found";
            return false;
        }
        catch (Exception ex)
        {
            _initError = $"NVML error: {ex.Message}";
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_initialized)
        {
            try { _ = NvmlShutdown(); } catch { /* ignore on teardown */ }
            _initialized = false;
            _device = IntPtr.Zero;
        }
    }
}
