using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AorusControl.Core.Hardware;

public sealed record CoreClockSampleReport(
    long AffinityMask,
    int SampleCount,
    double PcorePeakMHz,
    double PcoreAvgActiveMHz,
    double EcorePeakMHz,
    double EcoreAvgActiveMHz,
    double[] PerCorePeakMHz);

/// <summary>
/// Affinity-pinned per-logical-CPU clock probe using Windows PDH Processor Information counters.
/// For i7-14650HX (24 logical processors): 0..15 are P-core HT threads (0xFFFF), 16..23 are E-cores (0xFF0000).
/// </summary>
public static class PerCoreClockProbe
{
    public const long PcoreAffinityMask = 0xFFFF;
    public const long EcoreAffinityMask = 0xFF0000;
    public const int PcoreLogicalCount = 16;
    public const int TotalLogicalCount = 24;

    private const uint PdhFmtDouble = 0x00000200;

    [StructLayout(LayoutKind.Explicit)]
    private struct PdhFmtCounterValue
    {
        [FieldOffset(0)]
        public uint CStatus;

        [FieldOffset(8)]
        public double DoubleValue;
    }

    [DllImport("pdh.dll", EntryPoint = "PdhOpenQueryW", CharSet = CharSet.Unicode)]
    private static extern int PdhOpenQuery(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", CharSet = CharSet.Unicode)]
    private static extern int PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll", EntryPoint = "PdhCollectQueryData")]
    private static extern int PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterValue")]
    private static extern int PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PdhFmtCounterValue pValue);

    [DllImport("pdh.dll", EntryPoint = "PdhCloseQuery")]
    private static extern int PdhCloseQuery(IntPtr hQuery);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr SetThreadAffinityMask(IntPtr hThread, UIntPtr dwThreadAffinityMask);

    public static bool IsPcoreLogicalIndex(int logicalIndex) =>
        logicalIndex >= 0 && logicalIndex < PcoreLogicalCount;

    public static bool IsEcoreLogicalIndex(int logicalIndex) =>
        logicalIndex >= PcoreLogicalCount && logicalIndex < TotalLogicalCount;

    public static CoreClockSampleReport RunPinnedProbe(long affinityMask, int durationMs = 1500)
    {
        int cpuCount = Environment.ProcessorCount;
        var perCorePeak = new double[cpuCount];
        var pActiveReadings = new List<double>();
        var eActiveReadings = new List<double>();
        int sampleCount = 0;

        if (PdhOpenQuery(null, IntPtr.Zero, out IntPtr query) != 0)
            throw new InvalidOperationException("PdhOpenQuery failed");

        try
        {
            var freqCounters = new IntPtr[cpuCount];
            var perfCounters = new IntPtr[cpuCount];

            for (int i = 0; i < cpuCount; i++)
            {
                string freqPath = $"\\Processor Information(0,{i})\\Processor Frequency";
                string perfPath = $"\\Processor Information(0,{i})\\% Processor Performance";
                if (PdhAddEnglishCounterW(query, freqPath, IntPtr.Zero, out freqCounters[i]) != 0)
                    throw new InvalidOperationException($"Failed to add counter {freqPath}");
                if (PdhAddEnglishCounterW(query, perfPath, IntPtr.Zero, out perfCounters[i]) != 0)
                    throw new InvalidOperationException($"Failed to add counter {perfPath}");
            }

            // Initial baseline collect required for rate counters
            _ = PdhCollectQueryData(query);

            using var stopEvent = new ManualResetEventSlim(false);
            Exception? workerError = null;
            var worker = new Thread(() =>
            {
                Thread.BeginThreadAffinity();
                try
                {
                    UIntPtr prevMask = SetThreadAffinityMask(GetCurrentThread(), (UIntPtr)(ulong)affinityMask);
                    if (prevMask == UIntPtr.Zero)
                    {
                        workerError = new InvalidOperationException($"SetThreadAffinityMask(0x{affinityMask:X}) failed");
                        return;
                    }

                    double acc = 1.0001;
                    while (!stopEvent.IsSet)
                    {
                        for (int k = 0; k < 250000; k++)
                            acc = acc * 1.0000001 + 0.0000003;
                    }
                    GC.KeepAlive(acc);
                }
                finally
                {
                    Thread.EndThreadAffinity();
                }
            })
            {
                IsBackground = true,
                Name = $"ClockProbe_0x{affinityMask:X}"
            };

            worker.Start();
            try
            {
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < durationMs)
                {
                    Thread.Sleep(350);
                    if (workerError != null)
                        throw workerError;

                    if (PdhCollectQueryData(query) != 0)
                        continue;

                    sampleCount++;
                    for (int i = 0; i < cpuCount; i++)
                    {
                        if (PdhGetFormattedCounterValue(freqCounters[i], PdhFmtDouble, out _, out PdhFmtCounterValue fVal) != 0 || fVal.CStatus != 0)
                            continue;
                        if (PdhGetFormattedCounterValue(perfCounters[i], PdhFmtDouble, out _, out PdhFmtCounterValue pVal) != 0 || pVal.CStatus != 0)
                            continue;

                        double mhz = Math.Round(fVal.DoubleValue * (pVal.DoubleValue / 100.0), 0);
                        if (mhz > perCorePeak[i])
                            perCorePeak[i] = mhz;

                        if (mhz > 400)
                        {
                            if (IsPcoreLogicalIndex(i))
                                pActiveReadings.Add(mhz);
                            else if (IsEcoreLogicalIndex(i))
                                eActiveReadings.Add(mhz);
                        }
                    }
                }
            }
            finally
            {
                stopEvent.Set();
                worker.Join(1000);
            }
        }
        finally
        {
            _ = PdhCloseQuery(query);
        }

        double pPeak = 0;
        double ePeak = 0;
        for (int i = 0; i < perCorePeak.Length; i++)
        {
            if (IsPcoreLogicalIndex(i)) pPeak = Math.Max(pPeak, perCorePeak[i]);
            else if (IsEcoreLogicalIndex(i)) ePeak = Math.Max(ePeak, perCorePeak[i]);
        }

        double pAvg = pActiveReadings.Count > 0 ? Math.Round(pActiveReadings.Average(), 0) : 0;
        double eAvg = eActiveReadings.Count > 0 ? Math.Round(eActiveReadings.Average(), 0) : 0;

        return new CoreClockSampleReport(affinityMask, sampleCount, pPeak, pAvg, ePeak, eAvg, perCorePeak);
    }
}
