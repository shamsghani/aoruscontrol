using System.Runtime.InteropServices;
using AorusControl.Core.Models;

namespace AorusControl.Core.Hardware;

/// <summary>
/// Strictly passive, read-only per-logical-CPU clock reader using PDH counters.
/// Generates zero synthetic load and reuses a persistent PDH query across 1s ticks.
/// </summary>
public sealed class PassiveCoreClockReader : IDisposable
{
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

    private readonly int _cpuCount = Environment.ProcessorCount;
    private IntPtr _query;
    private IntPtr[]? _freqCounters;
    private IntPtr[]? _perfCounters;
    private bool _baselineCollected;
    private string? _initError;
    private bool _disposed;

    public CpuClockTelemetry ReadSnapshot()
    {
        if (_disposed)
            return new CpuClockTelemetry { IsAvailable = false, Error = "Clock reader disposed" };

        if (!EnsureInitialized())
            return new CpuClockTelemetry { IsAvailable = false, Error = _initError ?? "PDH unavailable" };

        if (!_baselineCollected)
        {
            _ = PdhCollectQueryData(_query);
            _baselineCollected = true;
            Thread.Sleep(50);
        }

        if (PdhCollectQueryData(_query) != 0)
            return new CpuClockTelemetry { IsAvailable = false, Error = "PdhCollectQueryData failed" };

        var perCore = new int[_cpuCount];
        var pValues = new List<int>();
        var eValues = new List<int>();
        int validCount = 0;

        for (int i = 0; i < _cpuCount; i++)
        {
            if (PdhGetFormattedCounterValue(_freqCounters![i], PdhFmtDouble, out _, out PdhFmtCounterValue fVal) != 0 || fVal.CStatus != 0)
                continue;
            if (PdhGetFormattedCounterValue(_perfCounters![i], PdhFmtDouble, out _, out PdhFmtCounterValue pVal) != 0 || pVal.CStatus != 0)
                continue;

            int mhz = (int)Math.Round(fVal.DoubleValue * (pVal.DoubleValue / 100.0));
            perCore[i] = mhz;
            if (mhz <= 0)
                continue;

            validCount++;
            if (PerCoreClockProbe.IsPcoreLogicalIndex(i))
                pValues.Add(mhz);
            else if (PerCoreClockProbe.IsEcoreLogicalIndex(i))
                eValues.Add(mhz);
        }

        if (validCount == 0)
            return new CpuClockTelemetry { IsAvailable = false, Error = "Awaiting valid PDH rate sample" };

        return new CpuClockTelemetry
        {
            IsAvailable = true,
            PcoreMaxMHz = pValues.Count > 0 ? pValues.Max() : null,
            PcoreAvgMHz = pValues.Count > 0 ? (int)Math.Round(pValues.Average()) : null,
            EcoreMaxMHz = eValues.Count > 0 ? eValues.Max() : null,
            EcoreAvgMHz = eValues.Count > 0 ? (int)Math.Round(eValues.Average()) : null,
            PerCoreMHz = perCore
        };
    }

    private bool EnsureInitialized()
    {
        if (_query != IntPtr.Zero && _freqCounters != null && _perfCounters != null)
            return true;

        if (_initError != null)
            return false;

        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0 || _query == IntPtr.Zero)
            {
                _initError = "PdhOpenQuery failed";
                return false;
            }

            _freqCounters = new IntPtr[_cpuCount];
            _perfCounters = new IntPtr[_cpuCount];

            for (int i = 0; i < _cpuCount; i++)
            {
                string freqPath = $"\\Processor Information(0,{i})\\Processor Frequency";
                string perfPath = $"\\Processor Information(0,{i})\\% Processor Performance";
                if (PdhAddEnglishCounterW(_query, freqPath, IntPtr.Zero, out _freqCounters[i]) != 0 ||
                    PdhAddEnglishCounterW(_query, perfPath, IntPtr.Zero, out _perfCounters[i]) != 0)
                {
                    _ = PdhCloseQuery(_query);
                    _query = IntPtr.Zero;
                    _initError = $"Failed to add PDH counter for CPU {i}";
                    return false;
                }
            }

            _ = PdhCollectQueryData(_query);
            _baselineCollected = true;
            return true;
        }
        catch (Exception ex)
        {
            if (_query != IntPtr.Zero)
            {
                _ = PdhCloseQuery(_query);
                _query = IntPtr.Zero;
            }
            _initError = ex.Message;
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_query != IntPtr.Zero)
        {
            _ = PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }
}
