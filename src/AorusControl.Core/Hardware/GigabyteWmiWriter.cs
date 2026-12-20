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

public sealed record EcFlagWriteResult(
    bool Success,
    bool Verified,
    string MethodName,
    byte RequestedValue,
    int? ActualValue,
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
    public FanWriteResult SetFixedFans(int duty, GigabyteWmiReader reader, Action<string>? afterWriteBeforeReadbackHook = null)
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

        afterWriteBeforeReadbackHook?.Invoke("SetFixedFans");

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

    /// <summary>
    /// Observed polarity per EC setter method.
    /// SetDynamicBoostStatus is inverted relative to GetDynamicBoostStatus on this AORUS 16X ASG:
    /// Set(1) -> Get()==0 (Dynamic Boost ON, 109-140 W), Set(0) -> Get()==1 (Dynamic Boost OFF, 95.00 W).
    /// </summary>
    public static bool IsGetterInverted(string methodName) =>
        methodName.Equals("SetDynamicBoostStatus", StringComparison.OrdinalIgnoreCase);

    public static byte ToSetterArg(string methodName, byte desiredGetterValue)
    {
        if (desiredGetterValue > 1)
            throw new ArgumentOutOfRangeException(nameof(desiredGetterValue), desiredGetterValue, $"{methodName} accepts only binary values 0 or 1.");
        return IsGetterInverted(methodName) ? (byte)(1 - desiredGetterValue) : desiredGetterValue;
    }

    public static byte ToExpectedGetter(string methodName, byte setterArg)
    {
        if (setterArg > 1)
            throw new ArgumentOutOfRangeException(nameof(setterArg), setterArg, $"{methodName} accepts only binary values 0 or 1.");
        return IsGetterInverted(methodName) ? (byte)(1 - setterArg) : setterArg;
    }

    /// <summary>
    /// Getter-as-source-of-truth restore helper: reads baseline first, writes expected setter arg,
    /// polls read-back over ~2.5 s without re-writing, and if still mismatched tries the opposite
    /// setter arg once with read-back.
    /// </summary>
    public static EcFlagWriteResult RestoreBinaryFlagWithFallback(
        string methodName,
        byte desiredGetterValue,
        bool getterInverted,
        Func<int?> readGetter,
        Action<byte> writeSetter,
        Action<int> sleepMs)
    {
        if (desiredGetterValue > 1)
            throw new ArgumentOutOfRangeException(nameof(desiredGetterValue), desiredGetterValue, $"{methodName} accepts only binary values 0 or 1.");

        int? current = readGetter();
        if (current == desiredGetterValue)
        {
            return new EcFlagWriteResult(true, true, methodName, desiredGetterValue, current,
                $"Already at baseline getter {methodName}={current}; no write needed");
        }

        byte primarySetter = getterInverted ? (byte)(1 - desiredGetterValue) : desiredGetterValue;
        int[] waitScheduleMs = [250, 500, 750, 1000];

        writeSetter(primarySetter);
        int? actual = null;
        foreach (int wait in waitScheduleMs)
        {
            sleepMs(wait);
            actual = readGetter();
            if (actual == desiredGetterValue)
            {
                return new EcFlagWriteResult(true, true, methodName, primarySetter, actual,
                    $"Restored {methodName}(setter={primarySetter}) -> getter={actual}");
            }
        }

        byte oppositeSetter = (byte)(1 - primarySetter);
        writeSetter(oppositeSetter);
        foreach (int wait in waitScheduleMs)
        {
            sleepMs(wait);
            actual = readGetter();
            if (actual == desiredGetterValue)
            {
                return new EcFlagWriteResult(true, true, methodName, oppositeSetter, actual,
                    $"Restored {methodName} via opposite-value fallback (setter={oppositeSetter}) -> getter={actual}");
            }
        }

        return new EcFlagWriteResult(true, false, methodName, oppositeSetter, actual,
            $"Restore mismatch for {methodName}: target getter={desiredGetterValue}; tried setter={primarySetter} and {oppositeSetter}; final getter={actual?.ToString() ?? "null"}");
    }

    public EcFlagWriteResult SetAutoFanStatus(bool enable, GigabyteWmiReader reader) =>
        ApplyBinaryEcFlag("SetAutoFanStatus", enable ? (byte)1 : (byte)0, reader, ec => ec.AutoFanStatus);

    public EcFlagWriteResult SetStepFanStatus(bool enable, GigabyteWmiReader reader) =>
        ApplyBinaryEcFlag("SetStepFanStatus", enable ? (byte)1 : (byte)0, reader, ec => ec.StepFanStatus);

    public EcFlagWriteResult SetNvThermalTarget(byte value, GigabyteWmiReader reader) =>
        ApplyBinaryEcFlag("SetNvThermalTarget", value, reader, ec => ec.NvThermalTarget);

    public EcFlagWriteResult SetDynamicBoostStatus(byte value, GigabyteWmiReader reader) =>
        ApplyBinaryEcFlag("SetDynamicBoostStatus", value, reader, ec => ec.DynamicBoostStatus);

    public EcFlagWriteResult SetAIBoostStatus(byte value, GigabyteWmiReader reader) =>
        ApplyBinaryEcFlag("SetAIBoostStatus", value, reader, ec => ec.AiBoostStatus);

    public EcFlagWriteResult RestoreAutoFanToBaseline(byte baselineGetter, GigabyteWmiReader reader) =>
        RestoreBinaryEcFlagToBaseline("SetAutoFanStatus", baselineGetter, reader, ec => ec.AutoFanStatus);

    public EcFlagWriteResult RestoreStepFanToBaseline(byte baselineGetter, GigabyteWmiReader reader) =>
        RestoreBinaryEcFlagToBaseline("SetStepFanStatus", baselineGetter, reader, ec => ec.StepFanStatus);

    public EcFlagWriteResult RestoreNvThermalTargetToBaseline(byte baselineGetter, GigabyteWmiReader reader) =>
        RestoreBinaryEcFlagToBaseline("SetNvThermalTarget", baselineGetter, reader, ec => ec.NvThermalTarget);

    public EcFlagWriteResult RestoreDynamicBoostToBaseline(byte baselineGetter, GigabyteWmiReader reader) =>
        RestoreBinaryEcFlagToBaseline("SetDynamicBoostStatus", baselineGetter, reader, ec => ec.DynamicBoostStatus);

    public EcFlagWriteResult RestoreAIBoostToBaseline(byte baselineGetter, GigabyteWmiReader reader) =>
        RestoreBinaryEcFlagToBaseline("SetAIBoostStatus", baselineGetter, reader, ec => ec.AiBoostStatus);

    private EcFlagWriteResult RestoreBinaryEcFlagToBaseline(
        string methodName,
        byte baselineGetterValue,
        GigabyteWmiReader reader,
        Func<EcTelemetry, int?> readbackSelector)
    {
        if (baselineGetterValue > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(baselineGetterValue),
                baselineGetterValue,
                $"{methodName} accepts only binary values 0 or 1.");
        }

        if (_disposed)
            return new EcFlagWriteResult(false, false, methodName, baselineGetterValue, null, "Writer disposed");

        if (!EnsureConnected(out string? connError))
            return new EcFlagWriteResult(false, false, methodName, baselineGetterValue, null, connError ?? "Unable to connect to GB_WMIACPI_Set");

        try
        {
            return RestoreBinaryFlagWithFallback(
                methodName,
                baselineGetterValue,
                IsGetterInverted(methodName),
                () =>
                {
                    EcTelemetry snap = reader.ReadSnapshot();
                    return snap.IsAvailable ? readbackSelector(snap) : null;
                },
                arg => InvokeDataByte(methodName, arg),
                Thread.Sleep);
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            return new EcFlagWriteResult(false, false, methodName, baselineGetterValue, null, $"Access denied -- run as Administrator to invoke {methodName}");
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            return new EcFlagWriteResult(false, false, methodName, baselineGetterValue, null, $"Access denied -- run as Administrator to invoke {methodName}");
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            return new EcFlagWriteResult(false, false, methodName, baselineGetterValue, null, $"WMI write error ({methodName}): {ex.Message}");
        }
    }

    private EcFlagWriteResult ApplyBinaryEcFlag(
        string methodName,
        byte value,
        GigabyteWmiReader reader,
        Func<EcTelemetry, int?> readbackSelector)
    {
        if (value > 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                $"{methodName} accepts only binary values 0 or 1.");
        }

        if (_disposed)
            return new EcFlagWriteResult(false, false, methodName, value, null, "Writer disposed");

        if (!EnsureConnected(out string? connError))
            return new EcFlagWriteResult(false, false, methodName, value, null, connError ?? "Unable to connect to GB_WMIACPI_Set");

        byte expectedGetter = ToExpectedGetter(methodName, value);

        try
        {
            InvokeDataByte(methodName, value);
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            return new EcFlagWriteResult(false, false, methodName, value, null, $"Access denied -- run as Administrator to invoke {methodName}");
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            return new EcFlagWriteResult(false, false, methodName, value, null, $"Access denied -- run as Administrator to invoke {methodName}");
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            return new EcFlagWriteResult(false, false, methodName, value, null, $"WMI write error ({methodName}): {ex.Message}");
        }

        int[] waitScheduleMs = [250, 500, 500, 500];
        EcTelemetry rb = new();
        int? actual = null;
        foreach (int wait in waitScheduleMs)
        {
            Thread.Sleep(wait);
            rb = reader.ReadSnapshot();
            if (!rb.IsAvailable)
                continue;

            actual = readbackSelector(rb);
            if (actual == expectedGetter)
            {
                return new EcFlagWriteResult(true, true, methodName, value, actual,
                    $"Verified {methodName}(setter={value}) -> getter={actual}");
            }
        }

        if (!rb.IsAvailable)
        {
            return new EcFlagWriteResult(true, false, methodName, value, null,
                $"Wrote {methodName}(setter={value}), but read-back failed: {rb.Error}");
        }

        return new EcFlagWriteResult(true, false, methodName, value, actual,
            $"Read-back mismatch for {methodName}: setter={value}, expected getter={expectedGetter}; got {actual?.ToString() ?? "null"}");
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
