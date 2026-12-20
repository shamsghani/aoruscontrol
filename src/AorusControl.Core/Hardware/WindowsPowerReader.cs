using System.Runtime.InteropServices;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.Core.Hardware;

/// <summary>
/// Strictly read-only reader for Windows power scheme, AC/DC line status, battery %, and P/E frequency caps.
/// </summary>
public sealed class WindowsPowerReader
{
    private readonly AcBatteryDrainTracker _acDrainTracker = new();
    private static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    private static readonly Guid ProcFreqMax = new("75b0ae3f-bce0-45a7-8c89-c9611c25e100");
    private static readonly Guid ProcFreqMaxClass1 = new("75b0ae3f-bce0-45a7-8c89-c9611c25e101");

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemBatteryState
    {
        public byte AcOnLine;
        public byte BatteryPresent;
        public byte Charging;
        public byte Discharging;
        public byte Spare1, Spare2, Spare3;
        public byte Tag;
        public uint MaxCapacity;
        public uint RemainingCapacity;
        public int Rate;
        public uint EstimatedTime;
        public uint DefaultAlert1;
        public uint DefaultAlert2;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus sps);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint PowerReadFriendlyName(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        IntPtr subGroupOfPowerSettingsGuid,
        IntPtr powerSettingGuid,
        byte[]? buffer,
        ref uint bufferSize);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadACValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint acValueIndex);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerReadDCValueIndex(
        IntPtr rootPowerKey,
        ref Guid schemeGuid,
        ref Guid subGroupOfPowerSettingsGuid,
        ref Guid powerSettingGuid,
        out uint dcValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint CallNtPowerInformation(
        int informationLevel,
        IntPtr inputBuffer,
        uint inputBufferLength,
        out SystemBatteryState outputBuffer,
        uint outputBufferLength);

    public PowerPlanTelemetry ReadSnapshot()
    {
        bool? onAc = null;
        int? battPct = null;

        if (GetSystemPowerStatus(out SystemPowerStatus sps))
        {
            onAc = sps.ACLineStatus switch
            {
                1 => true,
                0 => false,
                _ => null
            };
            if (sps.BatteryLifePercent <= 100)
                battPct = sps.BatteryLifePercent;
        }

        bool? battCharging = null;
        bool? battDischarging = null;
        double? battRateW = null;
        int? battRemMWh = null;
        int? battMaxMWh = null;
        if (CallNtPowerInformation(5, IntPtr.Zero, 0, out SystemBatteryState sbs, (uint)Marshal.SizeOf<SystemBatteryState>()) == 0
            && sbs.BatteryPresent != 0)
        {
            onAc ??= sbs.AcOnLine != 0;
            battCharging = sbs.Charging != 0;
            battDischarging = sbs.Discharging != 0;
            if (sbs.Rate != int.MinValue)
                battRateW = Math.Round(sbs.Rate / 1000.0, 2);
            battRemMWh = (int)sbs.RemainingCapacity;
            battMaxMWh = (int)sbs.MaxCapacity;
        }

        Guid? schemeGuid = GetActiveSchemeGuid();
        string? schemeName = schemeGuid.HasValue ? ReadSchemeFriendlyName(schemeGuid.Value) : null;

        int? pCoreCap = null;
        int? eCoreCap = null;
        if (schemeGuid.HasValue)
        {
            pCoreCap = ReadFreqCap(schemeGuid.Value, ProcFreqMaxClass1, onAc ?? true);
            eCoreCap = ReadFreqCap(schemeGuid.Value, ProcFreqMax, onAc ?? true);
        }

        AcBatteryDrainState drainState = _acDrainTracker.Update(DateTime.UtcNow, onAc, battRateW, battRemMWh);

        return new PowerPlanTelemetry
        {
            OnAcPower = onAc,
            BatteryPercent = battPct,
            BatteryCharging = battCharging,
            BatteryDischarging = battDischarging,
            BatteryRateWatts = battRateW,
            BatteryRemainingMWh = battRemMWh,
            BatteryFullChargeMWh = battMaxMWh,
            IsDrainingOnAc = drainState.IsConfirmedDrain,
            IsBatterySignFlipSuspected = drainState.IsSuspectedSignFlip,
            ActivePlanGuid = schemeGuid,
            ActivePlanName = schemeName,
            PcoreMaxFreqMHz = pCoreCap,
            EcoreMaxFreqMHz = eCoreCap
        };
    }

    private static Guid? GetActiveSchemeGuid()
    {
        if (PowerGetActiveScheme(IntPtr.Zero, out IntPtr ptr) != 0 || ptr == IntPtr.Zero)
            return null;

        try
        {
            return Marshal.PtrToStructure<Guid>(ptr);
        }
        finally
        {
            LocalFree(ptr);
        }
    }

    private static string? ReadSchemeFriendlyName(Guid schemeGuid)
    {
        uint size = 0;
        _ = PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, null, ref size);
        if (size == 0)
            return null;

        var buffer = new byte[size];
        if (PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, buffer, ref size) != 0)
            return null;

        return System.Text.Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0');
    }

    private static int? ReadFreqCap(Guid schemeGuid, Guid settingGuid, bool onAc)
    {
        Guid sub = SubProcessor;
        uint rc = onAc
            ? PowerReadACValueIndex(IntPtr.Zero, ref schemeGuid, ref sub, ref settingGuid, out uint val)
            : PowerReadDCValueIndex(IntPtr.Zero, ref schemeGuid, ref sub, ref settingGuid, out val);

        return rc == 0 ? (int)val : null;
    }
}
