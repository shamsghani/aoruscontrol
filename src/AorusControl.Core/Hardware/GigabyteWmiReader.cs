using System.Management;
using System.Runtime.InteropServices;
using AorusControl.Core.Models;
using AorusControl.Core.Services;

namespace AorusControl.Core.Hardware;

/// <summary>
/// Strictly read-only reader for GIGABYTE EC/BIOS WMI class root\wmi:GB_WMIACPI_Get.
/// Performs no WMI write operations.
/// </summary>
public sealed class GigabyteWmiReader : IDisposable
{
    private const string WmiNamespace = @"\\.\root\wmi";
    private const string WmiGetClass = "GB_WMIACPI_Get";

    private static readonly (string Method, string OutProp)[] ConfigGetters =
    [
        // Fan / thermal / perf
        ("GetAutoFanStatus", "Data"),
        ("GetFixedFanStatus", "Data"),
        ("GetStepFanStatus", "Data"),
        ("GetFixedFanSpeed", "Data"),
        ("GetFanAdjustStatus", "Data"),
        ("GetFanPWMStatus", "Data"),
        ("GetFanSpeed", "Data"),
        ("GetFanHealth", "Data"),
        ("GetNvThermalTarget", "Data"),
        ("GetDynamicBoostStatus", "Data"),
        ("GetWhisperMode", "Data"),
        ("GetAIBoostStatus", "Data"),
        ("GetTurboMode", "Data"),
        ("GetSmartTurbo", "Data"),
        ("GetSmartTurboStatus", "Data"),
        ("GetEcValueBoostStatus", "Data"),
        ("GetVRStatus", "Data"),
        ("CheckHeavyLoading", "Status"),
        // Battery / charge
        ("GetChargePolicy", "Data"),
        ("GetChargeStop", "Data"),
        ("GetMaxCharge", "Data"),
        ("GetSmartCharge", "Data"),
        ("GetBatteryHealth", "Data"),
        ("GetBatteryNCM", "Data"),
        ("getPdChargeInStatus", "Data"),
        ("GetSleepUSBCharge", "Data"),
        ("GetHibernationUSBCharge", "Data"),
        // GPU / display / peripherals
        ("GetPEGorSG", "Data"),
        ("GetPEG2orSG2", "Data"),
        ("getSecondDisplay", "Data"),
        ("GetKeyBoardBackLight", "Data"),
        ("getKBSetting", "Data"),
        ("getFnKeyLockStatus", "Data"),
        ("GetTouchPad", "Data"),
        ("GetWinkeyBlocking", "Data"),
        ("GetCamera", "Data"),
        ("GetCamera2", "Data"),
        ("GetBluetooth", "Data"),
        ("GetWiFi", "Data"),
        ("GetBrightness", "Data"),
        ("GetBirightnessOff", "Data"),
        ("getPostAnimate", "Data"),
        ("getPwrLightDisplay", "Data"),
        ("getBatteryLightDisplay", "Data"),
        ("getHddLightDisplay", "Data"),
        ("GetOnboardLANStatus", "Data"),
        ("getAiPowerCtlCapability", "Data")
    ];

    private readonly HashSet<string> _unsupportedMethods = new(StringComparer.OrdinalIgnoreCase);
    private ManagementObject? _instance;
    private bool _disposed;

    public static int ByteSwap16(ushort raw) => ((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF);

    public static double DutyToPercent(int raw) => Math.Round(Math.Clamp(raw, 0, 229) / 229.0 * 100.0, 1);

    public static string InferFanMode(int? autoFan, int? fixedFan, int? stepFan, int? nvThermalTarget)
    {
        if (!autoFan.HasValue || !fixedFan.HasValue || !stepFan.HasValue || !nvThermalTarget.HasValue)
            return "Unknown";

        return (autoFan.Value, fixedFan.Value, stepFan.Value, nvThermalTarget.Value) switch
        {
            (0, 0, 0, 1) => "Eco",
            (0, 0, 0, 0) => "Normal",
            (1, 0, 0, 0) => "Power / Gaming",
            (0, 1, 1, 0) => "Fixed / Turbo",
            (0, 0, 1, 0) => "Custom Curve",
            var (a, f, s, q) => $"Other (A={a} F={f} S={s} Q={q})"
        };
    }

    public EcTelemetry ReadSnapshot()
    {
        if (_disposed)
            return new EcTelemetry { IsAvailable = false, Error = "Reader disposed" };

        if (!EnsureConnected(out string? connError))
        {
            return new EcTelemetry
            {
                IsAvailable = false,
                Error = connError ?? "Unable to connect to GB_WMIACPI_Get"
            };
        }

        try
        {
            int? rawCpuTemp = InvokeDataInt("getCpuTemp");
            int? rawGpuTemp = InvokeDataInt("getGpuTemp1");
            int? cpuTemp = TelemetrySanity.SanitizeTempC(rawCpuTemp);
            int? gpuTemp = TelemetrySanity.SanitizeEcGpuTempC(rawGpuTemp, out bool gpuSleeping);
            int? rpm1Raw = InvokeDataInt("getRpm1");
            int? rpm2Raw = InvokeDataInt("getRpm2");
            int? cpuDuty = InvokeDataInt("GetCPUFanDuty");
            int? gpuDuty = InvokeDataInt("GetGPUFanDuty");
            int? autoFan = InvokeDataInt("GetAutoFanStatus");
            int? fixedFan = InvokeDataInt("GetFixedFanStatus");
            int? stepFan = InvokeDataInt("GetStepFanStatus");
            int? nvThermal = InvokeDataInt("GetNvThermalTarget");

            var (t1, t2, t3) = InvokeThermalData();

            return new EcTelemetry
            {
                IsAvailable = true,
                CpuTempC = cpuTemp,
                GpuTempC = gpuTemp,
                GpuTempSleeping = gpuSleeping,
                Thermal1C = t1,
                Thermal2C = t2,
                Thermal3C = t3,
                Fan1Rpm = TelemetrySanity.SanitizeFanRpm(rpm1Raw.HasValue ? ByteSwap16((ushort)rpm1Raw.Value) : null, cpuDuty),
                Fan2Rpm = TelemetrySanity.SanitizeFanRpm(rpm2Raw.HasValue ? ByteSwap16((ushort)rpm2Raw.Value) : null, gpuDuty),
                CpuFanDutyRaw = cpuDuty,
                GpuFanDutyRaw = gpuDuty,
                AutoFanStatus = autoFan,
                FixedFanStatus = fixedFan,
                StepFanStatus = stepFan,
                NvThermalTarget = nvThermal,
                DynamicBoostStatus = InvokeDataInt("GetDynamicBoostStatus"),
                WhisperMode = InvokeDataInt("GetWhisperMode"),
                AiBoostStatus = InvokeDataInt("GetAIBoostStatus"),
                TurboMode = InvokeDataInt("GetTurboMode"),
                FixedFanSpeed = InvokeDataInt("GetFixedFanSpeed"),
                ChargeStop = InvokeDataInt("GetChargeStop"),
                ChargePolicy = InvokeDataInt("GetChargePolicy"),
                BatteryHealth = InvokeDataInt("GetBatteryHealth"),
                BatteryRsoc = InvokeDataInt("GetBatteryRelativeStateOfCharge"),
                BatteryTempRaw = InvokeDataInt("GetBatteryTemperature"),
                PdChargeIn = InvokeDataInt("getPdChargeInStatus"),
                Peg2OrSg2 = InvokeDataInt("GetPEG2orSG2"),
                FanHealth = InvokeDataInt("GetFanHealth"),
                InferredFanMode = InferFanMode(autoFan, fixedFan, stepFan, nvThermal)
            };
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            return new EcTelemetry
            {
                IsAvailable = false,
                Error = "Access denied -- run as Administrator to read EC WMI sensors"
            };
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            return new EcTelemetry
            {
                IsAvailable = false,
                Error = "Access denied -- run as Administrator to read EC WMI sensors"
            };
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            return new EcTelemetry
            {
                IsAvailable = false,
                Error = $"WMI read error: {ex.Message}"
            };
        }
    }

    public IReadOnlyList<FanCurvePoint> ReadFanCurve(out string? error)
    {
        error = null;
        var points = new List<FanCurvePoint>(15);

        if (_disposed)
        {
            error = "Reader disposed";
            return points;
        }

        if (!EnsureConnected(out string? connError))
        {
            error = connError;
            return points;
        }

        try
        {
            for (byte i = 0; i < 15; i++)
            {
                using ManagementBaseObject inParams = _instance!.GetMethodParameters("GetFanIndexValue");
                inParams["Index"] = i;
                using ManagementBaseObject outParams = _instance.InvokeMethod("GetFanIndexValue", inParams, null!);
                int temp = Convert.ToInt32(outParams["Temperture"]);
                int duty = Convert.ToInt32(outParams["Value"]);
                points.Add(new FanCurvePoint(i, temp, duty));
            }
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            error = "Access denied -- run as Administrator to read EC fan curve";
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            error = "Access denied -- run as Administrator to read EC fan curve";
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            error = $"WMI fan curve error: {ex.Message}";
        }

        return points;
    }

    public IReadOnlyDictionary<string, string> ReadConfigState(
        out string? error,
        out IReadOnlyCollection<string> unsupportedMethods)
    {
        error = null;
        var state = new SortedDictionary<string, string>(StringComparer.Ordinal);

        if (_disposed)
        {
            error = "Reader disposed";
            unsupportedMethods = _unsupportedMethods.ToArray();
            return state;
        }

        if (!EnsureConnected(out string? connError))
        {
            error = connError;
            unsupportedMethods = _unsupportedMethods.ToArray();
            return state;
        }

        try
        {
            foreach (var (method, outProp) in ConfigGetters)
            {
                int? val = InvokeNamedInt(method, outProp);
                if (val.HasValue)
                    state[method] = val.Value.ToString();
            }

            string? deepFan = InvokeDeepFan();
            if (deepFan != null)
                state["GetDeepFan"] = deepFan;

            if (!_unsupportedMethods.Contains("GetFanIndexValue"))
            {
                try
                {
                    for (byte i = 0; i < 15; i++)
                    {
                        using ManagementBaseObject inParams = _instance!.GetMethodParameters("GetFanIndexValue");
                        inParams["Index"] = i;
                        using ManagementBaseObject outParams = _instance.InvokeMethod("GetFanIndexValue", inParams, null!);
                        int temp = Convert.ToInt32(outParams["Temperture"]);
                        int duty = Convert.ToInt32(outParams["Value"]);
                        state[$"FanCurve[{i:D2}]"] = $"{temp}C:{duty}";
                    }
                }
                catch (ManagementException ex) when (!IsAccessDenied(ex))
                {
                    if (!CoreProtectedGetters.Contains("GetFanIndexValue") &&
                        ex.ErrorCode is ManagementStatus.NotFound or ManagementStatus.InvalidMethod or ManagementStatus.NotSupported or ManagementStatus.InvalidObject)
                    {
                        _unsupportedMethods.Add("GetFanIndexValue");
                    }
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            ResetInstance();
            error = "Access denied -- run as Administrator to read EC WMI sensors";
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            ResetInstance();
            error = "Access denied -- run as Administrator to read EC WMI sensors";
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            ResetInstance();
            error = $"WMI config read error: {ex.Message}";
        }

        unsupportedMethods = _unsupportedMethods.OrderBy(x => x, StringComparer.Ordinal).ToArray();
        return state;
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

            using var wmiClass = new ManagementClass(scope, new ManagementPath(WmiGetClass), null);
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
                error = $"No WMI instances found for {WmiGetClass}";
                return false;
            }

            error = null;
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            error = "Access denied -- run as Administrator to read EC WMI sensors";
            return false;
        }
        catch (ManagementException ex) when (IsAccessDenied(ex))
        {
            error = "Access denied -- run as Administrator to read EC WMI sensors";
            return false;
        }
        catch (Exception ex) when (ex is ManagementException or COMException)
        {
            error = $"WMI connection failed: {ex.Message}";
            return false;
        }
    }

    public int? ReadPegOrSg()
    {
        if (_disposed || !EnsureConnected(out _))
            return null;

        try
        {
            return InvokeDataInt("GetPEGorSG");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or ManagementException or COMException)
        {
            ResetInstance();
            return null;
        }
    }

    private static readonly HashSet<string> CoreProtectedGetters = new(StringComparer.OrdinalIgnoreCase)
    {
        "getCpuTemp", "getGpuTemp1", "getRpm1", "getRpm2",
        "GetCPUFanDuty", "GetGPUFanDuty", "GetFixedFanStatus", "GetFixedFanSpeed",
        "GetAutoFanStatus", "GetStepFanStatus", "GetChargeStop", "GetChargePolicy",
        "GetNvThermalTarget", "GetFanIndexValue", "GetDynamicBoostStatus",
        "GetAIBoostStatus", "GetPEGorSG"
    };

    private int? InvokeDataInt(string methodName) => InvokeNamedInt(methodName, "Data");

    private int? InvokeNamedInt(string methodName, string outPropName)
    {
        if (_instance == null || _unsupportedMethods.Contains(methodName))
            return null;

        try
        {
            using ManagementBaseObject? outParams = _instance.InvokeMethod(methodName, null!, null!);
            if (outParams?.Properties[outPropName]?.Value is { } val)
                return Convert.ToInt32(val);
            return null;
        }
        catch (ManagementException ex) when (!IsAccessDenied(ex))
        {
            if (!CoreProtectedGetters.Contains(methodName) &&
                ex.ErrorCode is ManagementStatus.NotFound or ManagementStatus.InvalidMethod or ManagementStatus.NotSupported or ManagementStatus.InvalidObject)
            {
                _unsupportedMethods.Add(methodName);
            }
            return null;
        }
    }

    private string? InvokeDeepFan()
    {
        const string methodName = "GetDeepFan";
        if (_instance == null || _unsupportedMethods.Contains(methodName))
            return null;

        try
        {
            using ManagementBaseObject? outParams = _instance.InvokeMethod(methodName, null!, null!);
            if (outParams == null)
                return null;

            var parts = new string[5];
            for (int i = 0; i < 5; i++)
            {
                int t = outParams.Properties[$"Temperature{i}"]?.Value is { } tv ? Convert.ToInt32(tv) : 0;
                int s = outParams.Properties[$"Speed{i}"]?.Value is { } sv ? Convert.ToInt32(sv) : 0;
                parts[i] = $"{t}C:{s}";
            }
            return string.Join(", ", parts);
        }
        catch (ManagementException ex) when (!IsAccessDenied(ex))
        {
            if (!CoreProtectedGetters.Contains(methodName) &&
                ex.ErrorCode is ManagementStatus.NotFound or ManagementStatus.InvalidMethod or ManagementStatus.NotSupported or ManagementStatus.InvalidObject)
            {
                _unsupportedMethods.Add(methodName);
            }
            return null;
        }
    }

    private (int? T1, int? T2, int? T3) InvokeThermalData()
    {
        const string methodName = "GetThermalData";
        if (_instance == null || _unsupportedMethods.Contains(methodName))
            return (null, null, null);

        try
        {
            using ManagementBaseObject? outParams = _instance.InvokeMethod(methodName, null!, null!);
            if (outParams == null)
                return (null, null, null);

            int? t1 = outParams.Properties["Thermal1"]?.Value is { } v1 ? Convert.ToInt32(v1) : null;
            int? t2 = outParams.Properties["Thermal2"]?.Value is { } v2 ? Convert.ToInt32(v2) : null;
            int? t3 = outParams.Properties["Thermal3"]?.Value is { } v3 ? Convert.ToInt32(v3) : null;
            return (t1, t2, t3);
        }
        catch (ManagementException ex) when (!IsAccessDenied(ex))
        {
            _unsupportedMethods.Add(methodName);
            return (null, null, null);
        }
    }

    private static bool IsAccessDenied(ManagementException ex) =>
        ex.ErrorCode == ManagementStatus.AccessDenied ||
        ex.Message.Contains("Access denied", StringComparison.OrdinalIgnoreCase);

    private void ResetInstance()
    {
        _instance?.Dispose();
        _instance = null;
        _unsupportedMethods.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ResetInstance();
    }
}
