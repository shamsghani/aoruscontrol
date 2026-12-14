using System.Diagnostics;
using System.Runtime.InteropServices;
using AorusControl.Core.Models;

namespace AorusControl.Core.Hardware;

public sealed record GpuProbeReport(
    bool Success,
    int SampleCount,
    int? MinSmMHz,
    int? MaxSmMHz,
    double? AvgSmMHz,
    int? PeakTempC,
    double? PeakPowerW,
    int? PeakGpuUtilPct,
    bool AbortedForTemp,
    string? Error);

/// <summary>
/// Generates brief, throttled, low-power CUDA memory-copy activity directly on the NVIDIA dGPU
/// while sampling NVML clocks/power/temperature so clock locks can be verified safely at idle.
/// </summary>
public static class CudaLightProbe
{
    private const int CudaSuccess = 0;

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuInit")]
    private static extern int CuInit(uint flags);

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuDeviceGet")]
    private static extern int CuDeviceGet(out int device, int ordinal);

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuCtxCreate_v2")]
    private static extern int CuCtxCreateV2(out IntPtr pctx, uint flags, int dev);

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuMemAlloc_v2")]
    private static extern int CuMemAllocV2(out ulong dptr, UIntPtr byteSize);

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuMemsetD32_v2")]
    private static extern int CuMemsetD32V2(ulong dstDevice, uint ui, UIntPtr n);

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuMemcpyDtoD_v2")]
    private static extern int CuMemcpyDtoDV2(ulong dstDevice, ulong srcDevice, UIntPtr byteCount);

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuCtxSynchronize")]
    private static extern int CuCtxSynchronize();

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuMemFree_v2")]
    private static extern int CuMemFreeV2(ulong dptr);

    [DllImport("nvcuda.dll", CallingConvention = CallingConvention.Winapi, EntryPoint = "cuCtxDestroy_v2")]
    private static extern int CuCtxDestroyV2(IntPtr ctx);

    public static GpuProbeReport RunLightActivityAndSample(int durationMs = 3500, int maxSafeTempC = 65)
    {
        IntPtr ctx = IntPtr.Zero;
        ulong bufA = 0;
        ulong bufB = 0;
        const ulong bytes = 16UL * 1024 * 1024;
        const ulong uintCount = bytes / 4;

        try
        {
            int rc = CuInit(0);
            if (rc != CudaSuccess)
                return new GpuProbeReport(false, 0, null, null, null, null, null, null, false, $"cuInit failed (code {rc})");

            rc = CuDeviceGet(out int dev, 0);
            if (rc != CudaSuccess)
                return new GpuProbeReport(false, 0, null, null, null, null, null, null, false, $"cuDeviceGet failed (code {rc})");

            rc = CuCtxCreateV2(out ctx, 0, dev);
            if (rc != CudaSuccess || ctx == IntPtr.Zero)
                return new GpuProbeReport(false, 0, null, null, null, null, null, null, false, $"cuCtxCreate_v2 failed (code {rc})");

            if (CuMemAllocV2(out bufA, (UIntPtr)bytes) != CudaSuccess ||
                CuMemAllocV2(out bufB, (UIntPtr)bytes) != CudaSuccess)
            {
                return new GpuProbeReport(false, 0, null, null, null, null, null, null, false, "cuMemAlloc_v2 failed");
            }

            using var nvml = new NvmlReader();
            var smSamples = new List<int>();
            int? peakTemp = null;
            double? peakPower = null;
            int? peakUtil = null;
            bool aborted = false;

            var sw = Stopwatch.StartNew();
            long nextSampleMs = 0;
            uint iter = 0;

            while (sw.ElapsedMilliseconds < durationMs)
            {
                iter++;
                _ = CuMemsetD32V2(bufA, iter, (UIntPtr)uintCount);
                _ = CuMemcpyDtoDV2(bufB, bufA, (UIntPtr)bytes);
                _ = CuCtxSynchronize();

                if (sw.ElapsedMilliseconds >= nextSampleMs)
                {
                    nextSampleMs = sw.ElapsedMilliseconds + 200;
                    GpuTelemetry snap = nvml.ReadSnapshot();
                    if (snap.IsAvailable)
                    {
                        if (snap.GraphicsClockMHz.HasValue)
                            smSamples.Add(snap.GraphicsClockMHz.Value);
                        if (snap.TempC.HasValue)
                            peakTemp = peakTemp.HasValue ? Math.Max(peakTemp.Value, snap.TempC.Value) : snap.TempC.Value;
                        if (snap.PowerWatts.HasValue)
                            peakPower = peakPower.HasValue ? Math.Max(peakPower.Value, snap.PowerWatts.Value) : snap.PowerWatts.Value;
                        if (snap.GpuUtilPct.HasValue)
                            peakUtil = peakUtil.HasValue ? Math.Max(peakUtil.Value, snap.GpuUtilPct.Value) : snap.GpuUtilPct.Value;

                        if (snap.TempC.HasValue && snap.TempC.Value >= maxSafeTempC)
                        {
                            aborted = true;
                            break;
                        }
                    }
                }

                Thread.Sleep(15);
            }

            if (smSamples.Count == 0)
            {
                GpuTelemetry lastSnap = nvml.ReadSnapshot();
                if (lastSnap.GraphicsClockMHz.HasValue)
                    smSamples.Add(lastSnap.GraphicsClockMHz.Value);
            }

            int? minSm = smSamples.Count > 0 ? smSamples.Min() : null;
            int? maxSm = smSamples.Count > 0 ? smSamples.Max() : null;
            double? avgSm = smSamples.Count > 0 ? Math.Round(smSamples.Average(), 1) : null;
            return new GpuProbeReport(!aborted && smSamples.Count > 0, smSamples.Count, minSm, maxSm, avgSm, peakTemp, peakPower, peakUtil, aborted, aborted ? $"Aborted at >= {maxSafeTempC}C" : null);
        }
        catch (DllNotFoundException)
        {
            return new GpuProbeReport(false, 0, null, null, null, null, null, null, false, "nvcuda.dll not found");
        }
        catch (Exception ex)
        {
            return new GpuProbeReport(false, 0, null, null, null, null, null, null, false, ex.Message);
        }
        finally
        {
            if (bufB != 0) try { _ = CuMemFreeV2(bufB); } catch { /* ignore */ }
            if (bufA != 0) try { _ = CuMemFreeV2(bufA); } catch { /* ignore */ }
            if (ctx != IntPtr.Zero) try { _ = CuCtxDestroyV2(ctx); } catch { /* ignore */ }
        }
    }
}
