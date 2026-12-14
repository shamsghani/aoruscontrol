using System.Runtime.InteropServices;

namespace AorusControl.Core.Hardware;

/// <summary>
/// Registers OS-level Modern Standby (S0) suspend/resume, AC/DC power source, and
/// console display wake notifications via powrprof.dll callbacks so transitions are
/// detected immediately even without S3 suspend messages.
/// </summary>
public sealed class PowerEventListener : IDisposable
{
    private const uint DeviceNotifyCallback = 2;
    private const uint PbtApmSuspend = 0x0004;
    private const uint PbtApmResumeSuspend = 0x0007;
    private const uint PbtApmResumeAutomatic = 0x0012;
    private const uint PbtPowerSettingChange = 0x8013;

    private static readonly Guid GuidAcDcPowerSource = new("5d3e9a59-e9d5-4b00-a6bd-ff34ff516548");
    private static readonly Guid GuidConsoleDisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint DeviceNotifyCallbackRoutine(IntPtr context, uint type, IntPtr setting);

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceNotifySubscribeParameters
    {
        public DeviceNotifyCallbackRoutine Callback;
        public IntPtr Context;
    }

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerRegisterSuspendResumeNotification(
        uint flags,
        ref DeviceNotifySubscribeParameters recipient,
        out IntPtr registrationHandle);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerUnregisterSuspendResumeNotification(IntPtr registrationHandle);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerSettingRegisterNotification(
        ref Guid settingGuid,
        uint flags,
        ref DeviceNotifySubscribeParameters recipient,
        out IntPtr registrationHandle);

    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern uint PowerSettingUnregisterNotification(IntPtr registrationHandle);

    private readonly DeviceNotifyCallbackRoutine _suspendCallback;
    private readonly DeviceNotifyCallbackRoutine _acDcCallback;
    private readonly DeviceNotifyCallbackRoutine _displayCallback;

    private IntPtr _suspendHandle;
    private IntPtr _acDcHandle;
    private IntPtr _displayHandle;
    private bool? _lastAcState;
    private uint? _lastDisplayState;
    private bool _disposed;

    public event Action<bool, string>? PowerSourceChanged;
    public event Action<string>? SystemResumed;
    public event Action<string>? SystemSuspended;

    public bool IsRegistered { get; }
    public string? RegistrationError { get; }

    public PowerEventListener()
    {
        _suspendCallback = OnSuspendResumeCallback;
        _acDcCallback = OnAcDcCallback;
        _displayCallback = OnDisplayCallback;

        var errors = new List<string>();

        var suspendSub = new DeviceNotifySubscribeParameters { Callback = _suspendCallback, Context = IntPtr.Zero };
        uint rcSusp = PowerRegisterSuspendResumeNotification(DeviceNotifyCallback, ref suspendSub, out _suspendHandle);
        if (rcSusp != 0) errors.Add($"SuspendResume rc={rcSusp}");

        Guid acdc = GuidAcDcPowerSource;
        var acdcSub = new DeviceNotifySubscribeParameters { Callback = _acDcCallback, Context = IntPtr.Zero };
        uint rcAcDc = PowerSettingRegisterNotification(ref acdc, DeviceNotifyCallback, ref acdcSub, out _acDcHandle);
        if (rcAcDc != 0) errors.Add($"ACDC rc={rcAcDc}");

        Guid disp = GuidConsoleDisplayState;
        var dispSub = new DeviceNotifySubscribeParameters { Callback = _displayCallback, Context = IntPtr.Zero };
        uint rcDisp = PowerSettingRegisterNotification(ref disp, DeviceNotifyCallback, ref dispSub, out _displayHandle);
        if (rcDisp != 0) errors.Add($"DisplayState rc={rcDisp}");

        IsRegistered = rcSusp == 0 || rcAcDc == 0 || rcDisp == 0;
        RegistrationError = errors.Count > 0 ? string.Join("; ", errors) : null;
    }

    private uint OnSuspendResumeCallback(IntPtr context, uint type, IntPtr setting)
    {
        if (_disposed) return 0;

        switch (type)
        {
            case PbtApmSuspend:
                SystemSuspended?.Invoke("PowerRegister_APMSUSPEND");
                break;
            case PbtApmResumeSuspend:
                SystemResumed?.Invoke("PowerRegister_APMRESUMESUSPEND");
                break;
            case PbtApmResumeAutomatic:
                SystemResumed?.Invoke("PowerRegister_APMRESUMEAUTOMATIC");
                break;
        }
        return 0;
    }

    private uint OnAcDcCallback(IntPtr context, uint type, IntPtr setting)
    {
        if (_disposed || type != PbtPowerSettingChange || setting == IntPtr.Zero) return 0;
        if (!TryReadSettingDword(setting, out uint val)) return 0;

        // GUID_ACDC_POWER_SOURCE: 0 = AC, 1 = Battery (DC), 2 = Short-term UPS
        bool onAc = val == 0;
        if (_lastAcState.HasValue && _lastAcState.Value != onAc)
        {
            _lastAcState = onAc;
            PowerSourceChanged?.Invoke(onAc, $"PowerSetting_ACDC({val})");
        }
        else
        {
            _lastAcState = onAc;
        }
        return 0;
    }

    private uint OnDisplayCallback(IntPtr context, uint type, IntPtr setting)
    {
        if (_disposed || type != PbtPowerSettingChange || setting == IntPtr.Zero) return 0;
        if (!TryReadSettingDword(setting, out uint val)) return 0;

        // GUID_CONSOLE_DISPLAY_STATE: 0 = Off, 1 = On, 2 = Dimmed
        uint? prev = _lastDisplayState;
        _lastDisplayState = val;
        if (prev == 0 && val == 1)
        {
            SystemResumed?.Invoke("DisplayState_OffToOn");
        }
        return 0;
    }

    private static bool TryReadSettingDword(IntPtr settingPtr, out uint value)
    {
        value = 0;
        // POWERBROADCAST_SETTING layout: Guid PowerSetting (16 bytes) + uint DataLength (4 bytes) + Data (4+ bytes)
        int dataLength = Marshal.ReadInt32(settingPtr, 16);
        if (dataLength < 4) return false;
        value = unchecked((uint)Marshal.ReadInt32(settingPtr, 20));
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_suspendHandle != IntPtr.Zero)
        {
            _ = PowerUnregisterSuspendResumeNotification(_suspendHandle);
            _suspendHandle = IntPtr.Zero;
        }
        if (_acDcHandle != IntPtr.Zero)
        {
            _ = PowerSettingUnregisterNotification(_acDcHandle);
            _acDcHandle = IntPtr.Zero;
        }
        if (_displayHandle != IntPtr.Zero)
        {
            _ = PowerSettingUnregisterNotification(_displayHandle);
            _displayHandle = IntPtr.Zero;
        }
    }
}
