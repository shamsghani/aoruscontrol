using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Heimdall.Core.Models;

namespace Heimdall.Core.Hardware;

public sealed record HwinfoRawReading(int ReadingType, string Label, string Unit, double Value, string SensorName = "");

/// <summary>
/// Strictly read-only reader for HWiNFO Shared Memory (Global\HWiNFO_SENS_SM2).
/// Gracefully returns IsAvailable=false when HWiNFO Shared Memory Support is disabled,
/// and retries periodically so enabling it mid-session is picked up automatically.
/// </summary>
public sealed class HwinfoSharedMemoryReader : IDisposable
{
    public const string MapName = @"Global\HWiNFO_SENS_SM2";
    public const uint LiveSignature = 0x53695748; // "HWiS"
    public const uint DeadSignature = 0x44454144; // "DEAD"
    public const long MaxPollAgeSeconds = 15;

    public static bool ValidateHeader(
        uint signature,
        uint version,
        uint sizeOfReadingElement,
        uint numReadingElements,
        long pollTimeUnixSec,
        long nowUnixSec,
        out string? error)
    {
        if (signature == DeadSignature)
        {
            error = "HWiNFO shared memory stopped/expired (signature DEAD — re-enable Shared Memory in HWiNFO64)";
            return false;
        }
        if (signature != LiveSignature)
        {
            error = $"Invalid HWiNFO shared memory signature (0x{signature:X8})";
            return false;
        }
        if (version == 0 || sizeOfReadingElement < 316 || numReadingElements > 8192)
        {
            error = "Invalid HWiNFO shared memory header";
            return false;
        }
        if (pollTimeUnixSec <= 0)
        {
            error = "Invalid HWiNFO poll timestamp";
            return false;
        }
        long ageSec = nowUnixSec - pollTimeUnixSec;
        if (ageSec > MaxPollAgeSeconds)
        {
            error = $"HWiNFO shared memory stale (last update {ageSec}s ago)";
            return false;
        }
        error = null;
        return true;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Header
    {
        public uint Signature;
        public uint Version;
        public uint Revision;
        public long PollTime;
        public uint OffsetOfSensorSection;
        public uint SizeOfSensorElement;
        public uint NumSensorElements;
        public uint OffsetOfReadingSection;
        public uint SizeOfReadingElement;
        public uint NumReadingElements;
    }

    private MemoryMappedFile? _mmf;
    private MemoryMappedViewAccessor? _accessor;
    private DateTime _lastOpenAttemptUtc = DateTime.MinValue;
    private string? _lastError = "HWiNFO shared memory not connected";
    private bool _disposed;

    public HwinfoTelemetry ReadSnapshot()
    {
        IReadOnlyList<HwinfoRawReading>? readings = ReadRawReadings(out string? error);
        if (readings == null)
            return new HwinfoTelemetry { IsAvailable = false, Error = error };

        return MatchReadings(readings);
    }

    public IReadOnlyList<HwinfoRawReading> ReadAllTemperatureReadings(out string? error)
    {
        IReadOnlyList<HwinfoRawReading>? readings = ReadRawReadings(out error);
        if (readings == null)
            return [];

        return readings.Where(r => r.ReadingType == 1).ToList();
    }

    private IReadOnlyList<HwinfoRawReading>? ReadRawReadings(out string? error)
    {
        error = null;
        if (_disposed)
        {
            error = "HWiNFO reader disposed";
            return null;
        }

        if (!EnsureOpened())
        {
            error = _lastError;
            return null;
        }

        try
        {
            long capacity = _accessor!.Capacity;
            int headerSize = Marshal.SizeOf<Header>();
            if (capacity < headerSize)
            {
                error = "HWiNFO shared memory buffer too small";
                return null;
            }

            _accessor.Read(0, out Header hdr);
            if (!ValidateHeader(
                    hdr.Signature,
                    hdr.Version,
                    hdr.SizeOfReadingElement,
                    hdr.NumReadingElements,
                    hdr.PollTime,
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                    out string? hdrErr))
            {
                CloseMapping();
                _lastError = hdrErr;
                error = hdrErr;
                return null;
            }

            long requiredEnd = (long)hdr.OffsetOfReadingSection + (long)hdr.NumReadingElements * hdr.SizeOfReadingElement;
            if (requiredEnd > capacity)
            {
                CloseMapping();
                error = "HWiNFO reading section exceeds view size";
                return null;
            }

            string[] sensorNames = [];
            byte[] labelBuf = new byte[128];
            if (hdr.SizeOfSensorElement >= 264 && hdr.NumSensorElements is > 0 and <= 1024)
            {
                long sensorEnd = (long)hdr.OffsetOfSensorSection + (long)hdr.NumSensorElements * hdr.SizeOfSensorElement;
                if (sensorEnd <= capacity)
                {
                    sensorNames = new string[hdr.NumSensorElements];
                    for (uint s = 0; s < hdr.NumSensorElements; s++)
                    {
                        long sOff = (long)hdr.OffsetOfSensorSection + (long)s * hdr.SizeOfSensorElement;
                        _accessor.ReadArray(sOff + 136, labelBuf, 0, 128);
                        string sName = ReadNullTermString(labelBuf);
                        if (string.IsNullOrWhiteSpace(sName))
                        {
                            _accessor.ReadArray(sOff + 8, labelBuf, 0, 128);
                            sName = ReadNullTermString(labelBuf);
                        }
                        sensorNames[s] = sName;
                    }
                }
            }

            var readings = new List<HwinfoRawReading>((int)hdr.NumReadingElements);
            byte[] unitBuf = new byte[16];

            for (uint i = 0; i < hdr.NumReadingElements; i++)
            {
                long baseOff = (long)hdr.OffsetOfReadingSection + (long)i * hdr.SizeOfReadingElement;
                uint readingType = _accessor.ReadUInt32(baseOff);
                uint sensorIdx = _accessor.ReadUInt32(baseOff + 4);
                string sensorName = sensorIdx < sensorNames.Length ? sensorNames[sensorIdx] : string.Empty;

                _accessor.ReadArray(baseOff + 140, labelBuf, 0, 128);
                string labelUser = ReadNullTermString(labelBuf);
                if (string.IsNullOrWhiteSpace(labelUser))
                {
                    _accessor.ReadArray(baseOff + 12, labelBuf, 0, 128);
                    labelUser = ReadNullTermString(labelBuf);
                }

                _accessor.ReadArray(baseOff + 268, unitBuf, 0, 16);
                string unit = ReadNullTermString(unitBuf);
                double val = _accessor.ReadDouble(baseOff + 284);

                if (!string.IsNullOrWhiteSpace(labelUser) && !double.IsNaN(val) && !double.IsInfinity(val))
                    readings.Add(new HwinfoRawReading((int)readingType, labelUser, unit, val, sensorName));
            }

            return readings;
        }
        catch (Exception ex)
        {
            CloseMapping();
            _lastError = $"HWiNFO read error: {ex.Message}";
            error = _lastError;
            return null;
        }
    }

    public static HwinfoTelemetry MatchReadings(IReadOnlyList<HwinfoRawReading> readings)
    {
        double? cpuPkgC = null;
        double? coreMaxC = null;
        double? cpuPkgW = null;
        double? gpuHotspotC = null;
        double? gpuMemJuncC = null;
        double? battRateW = null;
        bool? coreThrot = null;
        bool? pkgThrot = null;
        bool? prochot = null;
        bool? pwrLim = null;
        var auxTemps = new SortedDictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (HwinfoRawReading r in readings)
        {
            string lbl = r.Label.Trim();

            if (r.ReadingType == 1) // Temperature
            {
                if (!cpuPkgC.HasValue && lbl.Equals("CPU Package", StringComparison.OrdinalIgnoreCase))
                    cpuPkgC = Math.Round(r.Value, 1);
                else if (!coreMaxC.HasValue && lbl.Equals("Core Max", StringComparison.OrdinalIgnoreCase))
                    coreMaxC = Math.Round(r.Value, 1);
                else if (!gpuHotspotC.HasValue &&
                         lbl.Contains("GPU", StringComparison.OrdinalIgnoreCase) &&
                         lbl.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase))
                    gpuHotspotC = Math.Round(r.Value, 1);
                else if (!gpuMemJuncC.HasValue &&
                         lbl.Contains("GPU", StringComparison.OrdinalIgnoreCase) &&
                         lbl.Contains("Memory Junction", StringComparison.OrdinalIgnoreCase))
                    gpuMemJuncC = Math.Round(r.Value, 1);

                if (!IsExcludedPrimaryOrPerCoreTemp(lbl) && r.Value is >= -20.0 and <= 150.0)
                {
                    string baseKey = BuildAuxTempKey(r.SensorName, lbl);
                    if (!string.IsNullOrEmpty(baseKey))
                    {
                        string key = baseKey;
                        int dup = 2;
                        while (auxTemps.ContainsKey(key))
                        {
                            key = $"{baseKey} #{dup++}";
                        }
                        auxTemps[key] = Math.Round(r.Value, 1);
                    }
                }
            }
            else if (r.ReadingType == 5) // Power
            {
                if (!cpuPkgW.HasValue && lbl.Equals("CPU Package Power", StringComparison.OrdinalIgnoreCase))
                    cpuPkgW = Math.Round(r.Value, 2);
                else if (!battRateW.HasValue && lbl.Contains("Charge Rate", StringComparison.OrdinalIgnoreCase))
                    battRateW = Math.Round(r.Value, 2);
            }
            else
            {
                bool flag = r.Value >= 0.5;
                if (lbl.Equals("Core Thermal Throttling", StringComparison.OrdinalIgnoreCase))
                    coreThrot = (coreThrot ?? false) || flag;
                else if (lbl.Equals("Package/Ring Thermal Throttling", StringComparison.OrdinalIgnoreCase))
                    pkgThrot = (pkgThrot ?? false) || flag;
                else if (lbl.Contains("PROCHOT", StringComparison.OrdinalIgnoreCase))
                    prochot = (prochot ?? false) || flag;
                else if (lbl.Contains("Power Limit Exceeded", StringComparison.OrdinalIgnoreCase))
                    pwrLim = (pwrLim ?? false) || flag;
            }
        }

        var flags = new List<string>();
        if (coreThrot == true) flags.Add("CoreThermThrot");
        if (pkgThrot == true) flags.Add("PkgThermThrot");
        if (prochot == true) flags.Add("PROCHOT");
        if (pwrLim == true) flags.Add("PwrLimExceeded");

        string auxSummary = auxTemps.Count > 0
            ? string.Join(";", auxTemps.Select(kv => $"{kv.Key}={kv.Value.ToString("F1", CultureInfo.InvariantCulture)}"))
            : string.Empty;

        return new HwinfoTelemetry
        {
            IsAvailable = readings.Count > 0,
            CpuPackageTempC = cpuPkgC,
            CoreMaxTempC = coreMaxC,
            CpuPackagePowerW = cpuPkgW,
            GpuHotspotTempC = gpuHotspotC,
            GpuMemoryJunctionTempC = gpuMemJuncC,
            BatteryChargeRateW = battRateW,
            CoreThermalThrottling = coreThrot,
            PackageThermalThrottling = pkgThrot,
            ProchotActive = prochot,
            PowerLimitExceeded = pwrLim,
            ThrottleSummary = flags.Count > 0 ? string.Join("|", flags) : "None",
            AuxTempsC = auxTemps,
            AuxTempsSummary = auxSummary
        };
    }

    public static bool IsExcludedPrimaryOrPerCoreTemp(string label)
    {
        if (string.IsNullOrWhiteSpace(label)) return true;
        string lbl = label.Trim();

        if (lbl.Equals("CPU Package", StringComparison.OrdinalIgnoreCase)
            || lbl.Equals("Core Max", StringComparison.OrdinalIgnoreCase)
            || lbl.Equals("Core Average", StringComparison.OrdinalIgnoreCase)
            || lbl.Equals("CPU IA Cores", StringComparison.OrdinalIgnoreCase)
            || lbl.Equals("CPU GT Cores", StringComparison.OrdinalIgnoreCase)
            || lbl.Equals("GPU Temperature", StringComparison.OrdinalIgnoreCase)
            || lbl.Equals("Ring/LLC", StringComparison.OrdinalIgnoreCase)
            || lbl.StartsWith("Core #", StringComparison.OrdinalIgnoreCase)
            || lbl.StartsWith("Core ", StringComparison.OrdinalIgnoreCase)
            || lbl.StartsWith("CPU Core #", StringComparison.OrdinalIgnoreCase)
            || lbl.StartsWith("P-core", StringComparison.OrdinalIgnoreCase)
            || lbl.StartsWith("E-core", StringComparison.OrdinalIgnoreCase)
            || lbl.Contains("Distance to TjMAX", StringComparison.OrdinalIgnoreCase)
            || lbl.Contains("Ring/LLC", StringComparison.OrdinalIgnoreCase)
            || (lbl.Contains("GPU", StringComparison.OrdinalIgnoreCase) && lbl.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return Regex.IsMatch(lbl, @"^Core\s*\d+$", RegexOptions.IgnoreCase);
    }

    public static string BuildAuxTempKey(string sensorName, string label)
    {
        string cleanLabel = SanitizeKeySegment(label);
        if (string.IsNullOrEmpty(cleanLabel))
            return string.Empty;

        string cleanSensor = ShortenSensorName(SanitizeKeySegment(sensorName));
        if (string.IsNullOrEmpty(cleanSensor))
            return cleanLabel;

        return $"{cleanSensor}: {cleanLabel}";
    }

    private static string SanitizeKeySegment(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var sb = new StringBuilder(raw.Length);
        bool prevSpace = false;
        foreach (char c in raw.Trim())
        {
            char mapped = c switch
            {
                ',' or ';' or '=' or '"' or '\r' or '\n' => ' ',
                _ => c
            };
            if (char.IsWhiteSpace(mapped))
            {
                if (!prevSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                sb.Append(mapped);
                prevSpace = false;
            }
        }
        return sb.ToString().Trim();
    }

    private static string ShortenSensorName(string sensorName)
    {
        if (string.IsNullOrEmpty(sensorName)) return string.Empty;
        if (sensorName.StartsWith("Intel Core", StringComparison.OrdinalIgnoreCase)) return "CPU";
        if (sensorName.StartsWith("NVIDIA GeForce", StringComparison.OrdinalIgnoreCase)) return "dGPU";
        if (sensorName.StartsWith("GIGABYTE", StringComparison.OrdinalIgnoreCase))
        {
            int colon = sensorName.IndexOf(':');
            if (colon >= 0 && colon + 1 < sensorName.Length)
                return sensorName[(colon + 1)..].Trim();
            return "Board";
        }
        if (sensorName.StartsWith("S.M.A.R.T.", StringComparison.OrdinalIgnoreCase))
            return sensorName.Replace("S.M.A.R.T.", "SSD", StringComparison.OrdinalIgnoreCase).Trim();
        return sensorName;
    }

    private bool EnsureOpened()
    {
        if (_mmf != null && _accessor != null)
            return true;

        DateTime now = DateTime.UtcNow;
        if ((now - _lastOpenAttemptUtc).TotalSeconds < 5.0)
            return false;
        _lastOpenAttemptUtc = now;

        try
        {
            _mmf = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
            _accessor = _mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            _lastError = null;
            return true;
        }
        catch (FileNotFoundException)
        {
            _lastError = "HWiNFO Shared Memory disabled/not running";
            CloseMapping();
            return false;
        }
        catch (Exception ex)
        {
            _lastError = ex.Message;
            CloseMapping();
            return false;
        }
    }

    private static string ReadNullTermString(byte[] bytes)
    {
        int nul = Array.IndexOf(bytes, (byte)0);
        int len = nul >= 0 ? nul : bytes.Length;
        return Encoding.UTF8.GetString(bytes, 0, len).Trim();
    }

    private void CloseMapping()
    {
        _accessor?.Dispose();
        _accessor = null;
        _mmf?.Dispose();
        _mmf = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CloseMapping();
    }
}
