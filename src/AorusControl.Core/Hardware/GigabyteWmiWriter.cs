using System.Management;
using System.Runtime.InteropServices;
using AorusControl.Core.Models;

namespace AorusControl.Core.Hardware;

public sealed record ChargeWriteResult(
    bool Success,
    bool Verified,
    byte RequestedPolicy,
    byte RequestedStop,
    int? ActualPolicy,
    int? ActualStop,
    string Message);

public sealed record FanWriteResult(
    bool Success,
    bool Verified,
    string Action,
    int? FixedFanStatus,
    int? FixedFanSpeed,
    int? CpuDuty,
    int? GpuDuty,
    int? Rpm1,
    int? Rpm2,
    string Message);

/// <summary>
/// EC/BIOS writer for battery charge limits (SetChargePolicy, SetChargeStop)
/// and verified fixed-fan override/release (SetFixedFanSpeed, SetFixedFanStatus).
/// </summary>
public sealed class GigabyteWmiWriter : IDisposable
{
    private const string WmiNamespace = @"\\.\root\wmi";
    private const string WmiSetClass = "GB_WMIACPI_Set";

    public const byte ChargePolicyFull = 0;
    public const byte ChargePolicyCustomStop = 4;
    public const int MinChargeStopPercent = 50;
    public const int MaxChargeStopPercent = 95;
    public const byte FullCapacityStopArg = 100;

    public const byte MinOverrideFanDuty = 57;
    public const byte MaxOverrideFanDuty = 229;

    private ManagementObject? _instance;
    private bool _disposed;

    public static (byte Policy, byte Stop) BuildChargeLimitArgs(int stopPercent)
    {
        if (stopPercent < MinChargeStopPercent || stopPercent > MaxChargeStopPercent)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stopPercent),
                stopPercent,
                $"Charge stop limit must be between {MinChargeStopPercent}% and {MaxChargeStopPercent}%.");
        }

        return (ChargePolicyCustomStop, (byte)stopPercent);
    }

    public static (byte Policy, byte Stop) BuildFullCapacityArgs() =>
        (ChargePolicyFull, FullCapacityStopArg);

    public static byte ValidateFixedFanDuty(int duty)
    {
        if (duty < MinOverrideFanDuty || duty > MaxOverrideFanDuty)
        {
            throw new ArgumentOutOfRangeException(
                nameof(duty),
                duty,
                $"Fixed fan override duty must be between {MinOverrideFanDuty} (~25%) and {MaxOverrideFanDuty} (100%).");
        }

        return (byte)duty;
    }

    public static bool VerifyChargeReadback(byte requestedPolicy, byte requestedStop, int? actualPolicy, int? actualStop)
    {
        if (!actualPolicy.HasValue || !actualStop.HasValue)
            return false;

        if (requestedPolicy == ChargePolicyCustomStop)
            return actualPolicy.Value == ChargePolicyCustomStop && actualStop.Value == requestedStop;

        if (requestedPolicy == ChargePolicyFull)
            return actualPolicy.Value == ChargePolicyFull && actualStop.Value is >= 95 and <= 100;

        return false;
    }

    public static string FormatChargeMode(int? policy, int? stop)
    {
        if (!policy.HasValue) return "Unknown";
        if (policy.Value == ChargePolicyFull) return "Full Capacity";
        if (policy.Value == ChargePolicyCustomStop)
        {
            return stop switch
            {
                60 => "Health (60%)",
                80 => "Balanced (80%)",
                { } s => $"Custom ({s}%)",
                _ => "Custom"
            };
        }
        return $"Policy {policy.Value} ({stop?.ToString() ?? "--"}%)";
    }

    public ChargeWriteResult SetChargeLimit(int stopPercent, GigabyteWmiReader reader)
    {
        var (policy, stop) = BuildChargeLimitArgs(stopPercent);
        return ApplyChargeSettings(policy, stop, reader);
    }

    public ChargeWriteResult SetFullCapacity(GigabyteWmiReader reader)
    {
        var (policy, stop) = BuildFullCapacityArgs();
        return ApplyChargeSettings(policy, stop, reader);
    }

    /// <summary>
    /// Overrides both fans to a fixed duty (57..229).
    /// Always calls SetFixedFanSpeed BEFORE SetFixedFanStatus(1) so 0 RPM is never latched.
    /// </summary>
    public FanWriteResult SetFixedFans(int duty, GigabyteWmiReader reader)
    {
        byte validDuty = ValidateFixedFanDuty(duty);
        if (_disposed)
            return new FanWriteResult(false, false, "SetFixedFans", null, null, null, null, null, null, "Writer disposed");

        if (!EnsureConnected(out string? connError))
            return new FanWriteResult(false, false, "SetFixedFans", null, null, null, null, null, null, connError ?? "Unable to connect to GB_WMIACPI_Set");

        try
        {
            InvokeDataByte("SetFixedFanSpeed", validDuty);
            InvokeDataByte("SetFixedFanStatus", 1);
            InvokeDataByte("SetFixedFanSpeed", validDuty);
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            return new FanWriteResult(false, false, "SetFixedFans", null, null, null, null, null, null, "Access denied -- run as Administrator to change fan settings");
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            return new FanWriteResult(false, false, "SetFixedFans", null, null, null, null, null, null, "Access denied -- run as Administrator to change fan settings");
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            return new FanWriteResult(false, false, "SetFixedFans", null, null, null, null, null, null, $"WMI write error: {ex.Message}");
        }

        Thread.Sleep(500);
        EcTelemetry rb = reader.ReadSnapshot();
        if (!rb.IsAvailable)
        {
            return new FanWriteResult(true, false, "SetFixedFans", null, null, null, null, null, null,
                $"Wrote SetFixedFanSpeed({validDuty}) + SetFixedFanStatus(1), but read-back failed: {rb.Error}");
        }

        bool verified = rb.FixedFanStatus == 1 && rb.FixedFanSpeed == validDuty;
        string msg = verified
            ? $"Verified fixed fans: Duty={validDuty}/229, FixedFan={rb.FixedFanStatus}, CPU/GPU={rb.CpuFanDutyRaw}/{rb.GpuFanDutyRaw}, RPM={rb.Fan1Rpm}/{rb.Fan2Rpm}"
            : $"Read-back mismatch: expected FixedFan=1 Speed={validDuty}; got FixedFan={rb.FixedFanStatus} Speed={rb.FixedFanSpeed}";

        return new FanWriteResult(true, verified, "SetFixedFans", rb.FixedFanStatus, rb.FixedFanSpeed, rb.CpuFanDutyRaw, rb.GpuFanDutyRaw, rb.Fan1Rpm, rb.Fan2Rpm, msg);
    }

    /// <summary>
    /// Releases fixed fan override back to EC firmware control via SetFixedFanStatus(0).
    /// </summary>
    public FanWriteResult ReleaseFixedFans(GigabyteWmiReader reader)
    {
        if (_disposed)
            return new FanWriteResult(false, false, "ReleaseFixedFans", null, null, null, null, null, null, "Writer disposed");

        if (!EnsureConnected(out string? connError))
            return new FanWriteResult(false, false, "ReleaseFixedFans", null, null, null, null, null, null, connError ?? "Unable to connect to GB_WMIACPI_Set");

        try
        {
            InvokeDataByte("SetFixedFanStatus", 0);
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            return new FanWriteResult(false, false, "ReleaseFixedFans", null, null, null, null, null, null, "Access denied -- run as Administrator to release fan override");
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            return new FanWriteResult(false, false, "ReleaseFixedFans", null, null, null, null, null, null, "Access denied -- run as Administrator to release fan override");
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            return new FanWriteResult(false, false, "ReleaseFixedFans", null, null, null, null, null, null, $"WMI write error: {ex.Message}");
        }

        Thread.Sleep(500);
        EcTelemetry rb = reader.ReadSnapshot();
        if (!rb.IsAvailable)
        {
            return new FanWriteResult(true, false, "ReleaseFixedFans", null, null, null, null, null, null,
                $"Wrote SetFixedFanStatus(0), but read-back failed: {rb.Error}");
        }

        bool verified = rb.FixedFanStatus == 0;
        string msg = verified
            ? $"Verified firmware release: FixedFan={rb.FixedFanStatus}, CPU/GPU={rb.CpuFanDutyRaw}/{rb.GpuFanDutyRaw}, RPM={rb.Fan1Rpm}/{rb.Fan2Rpm}"
            : $"Release mismatch: expected FixedFan=0; got FixedFan={rb.FixedFanStatus}";

        return new FanWriteResult(true, verified, "ReleaseFixedFans", rb.FixedFanStatus, rb.FixedFanSpeed, rb.CpuFanDutyRaw, rb.GpuFanDutyRaw, rb.Fan1Rpm, rb.Fan2Rpm, msg);
    }

    private ChargeWriteResult ApplyChargeSettings(byte policy, byte stop, GigabyteWmiReader reader)
    {
        if (_disposed)
            return new ChargeWriteResult(false, false, policy, stop, null, null, "Writer disposed");

        if (!EnsureConnected(out string? connError))
            return new ChargeWriteResult(false, false, policy, stop, null, null, connError ?? "Unable to connect to GB_WMIACPI_Set");

        try
        {
            InvokeDataByte("SetChargePolicy", policy);
            InvokeDataByte("SetChargeStop", stop);
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            return new ChargeWriteResult(false, false, policy, stop, null, null, "Access denied -- run as Administrator to change charge settings");
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            return new ChargeWriteResult(false, false, policy, stop, null, null, "Access denied -- run as Administrator to change charge settings");
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            return new ChargeWriteResult(false, false, policy, stop, null, null, $"WMI write error: {ex.Message}");
        }

        Thread.Sleep(150);
        EcTelemetry readback = reader.ReadSnapshot();
        if (!readback.IsAvailable)
        {
            return new ChargeWriteResult(
                true,
                false,
                policy,
                stop,
                null,
                null,
                $"Wrote Policy={policy}, Stop={stop}, but read-back failed: {readback.Error}");
        }

        bool verified = VerifyChargeReadback(policy, stop, readback.ChargePolicy, readback.ChargeStop);
        string modeLabel = FormatChargeMode(readback.ChargePolicy, readback.ChargeStop);
        string msg = verified
            ? $"Verified: {modeLabel} (Policy={readback.ChargePolicy}, Stop={readback.ChargeStop}%)"
            : $"Read-back mismatch: expected Policy={policy}, Stop={stop}; got Policy={readback.ChargePolicy}, Stop={readback.ChargeStop}";

        return new ChargeWriteResult(true, verified, policy, stop, readback.ChargePolicy, readback.ChargeStop, msg);
    }

    private void InvokeDataByte(string methodName, byte data)
    {
        using ManagementBaseObject inParams = _instance!.GetMethodParameters(methodName);
        inParams["Data"] = data;
        using ManagementBaseObject? _ = _instance.InvokeMethod(methodName, inParams, null!);
    }

    private bool EnsureConnected(out string? error)
    {
        if (_instance != null)
        {
            error = null;
            return true;
        }

        try
        {
            var options = new ConnectionOptions
            {
                EnablePrivileges = true,
                Impersonation = ImpersonationLevel.Impersonate
            };
            var scope = new ManagementScope(WmiNamespace, options);
            scope.Connect();

            using var wmiClass = new ManagementClass(scope, new ManagementPath(WmiSetClass), null);
            using ManagementObjectCollection instances = wmiClass.GetInstances();
            foreach (ManagementBaseObject obj in instances)
            {
                if (obj is ManagementObject mo)
                {
                    _instance = mo;
                    break;
                }
                obj.Dispose();
            }

            if (_instance == null)
            {
                error = $"No WMI instances found for {WmiSetClass}";
                return false;
            }

            error = null;
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            error = "Access denied -- run as Administrator to change charge settings";
            return false;
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            error = "Access denied -- run as Administrator to change charge settings";
            return false;
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            error = $"WMI connection failed: {ex.Message}";
            return false;
        }
    }

    private static bool IsAccessDenied(ManagementException ex) =>
        ex.ErrorCode == ManagementStatus.AccessDenied ||
        ex.Message.Contains("Access denied", StringComparison.OrdinalIgnoreCase);

    private void ResetInstance()
    {
        _instance?.Dispose();
        _instance = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ResetInstance();
    }
}
